using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace GameFilterStudio
{
    public class ReleaseUpdateInfo
    {
        public bool HasUpdate;
        public string LatestTag;
        public Version LatestVersion;
        public string DownloadUrl;
        public string ReleasePageUrl;
        public string Summary;
        public string ErrorMessage;
    }

    /// <summary>
    /// Zero-dependency GitHub Releases updater (TLS 1.2 + async progress download + PE validation + clean hot-swap restart).
    /// </summary>
    public static class UpdateManager
    {
        private const string LatestReleaseApi = "https://api.github.com/repos/NORIX521/MD-Filter/releases/latest";

        static UpdateManager()
        {
            try
            {
                // Ensure TLS 1.2 (3072) is enabled on .NET Framework 4.x
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
            }
            catch { }
        }

        public static Version GetCurrentVersion()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            return v ?? new Version(5, 6, 0, 0);
        }

        public static void CheckForUpdateAsync(Action<ReleaseUpdateInfo> onCompleted)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                ReleaseUpdateInfo info = CheckForUpdateSync();
                if (onCompleted != null) onCompleted(info);
            });
        }

        private static ReleaseUpdateInfo CheckForUpdateSync()
        {
            ReleaseUpdateInfo info = new ReleaseUpdateInfo();
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleaseApi);
                req.UserAgent = "MD-Filter-Updater";
                req.Accept = "application/vnd.github+json";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;

                string json;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    json = sr.ReadToEnd();
                }

                string tag = ExtractJsonString(json, "tag_name");
                string htmlUrl = ExtractJsonString(json, "html_url");
                string body = ExtractJsonString(json, "body");
                string exeUrl = ExtractExeDownloadUrl(json);

                if (string.IsNullOrEmpty(tag))
                {
                    info.ErrorMessage = "未检测到已发布的版本信息";
                    return info;
                }

                Version remoteVer = ParseVersion(tag);
                Version localVer = GetCurrentVersion();

                info.LatestTag = tag;
                info.LatestVersion = remoteVer;
                info.DownloadUrl = exeUrl;
                info.ReleasePageUrl = string.IsNullOrEmpty(htmlUrl) ? "https://github.com/NORIX521/MD-Filter/releases/latest" : htmlUrl;
                info.Summary = ExtractFirstLine(body);
                info.HasUpdate = (remoteVer != null && CompareMajorMinorBuild(remoteVer, localVer) > 0);
            }
            catch (WebException wex)
            {
                HttpWebResponse r = wex.Response as HttpWebResponse;
                if (r != null && (int)r.StatusCode == 403)
                    info.ErrorMessage = "GitHub 接口请求受限，请稍后再试";
                else
                    info.ErrorMessage = "连接 GitHub 失败，请检查网络";
            }
            catch (Exception ex)
            {
                info.ErrorMessage = "检查更新失败：" + ex.Message;
            }
            return info;
        }

        public static void DownloadAndInstallAsync(
            string downloadUrl,
            string tagName,
            Action<int> onProgress,
            Action<string> onError,
            Action onReadyToExit)
        {
            if (string.IsNullOrEmpty(downloadUrl))
            {
                if (onError != null) onError("该版本未附带可执行文件安装包");
                return;
            }

            string safeTag = Regex.Replace(tagName ?? "latest", @"[^a-zA-Z0-9\._\-]", "");
            string tempExe = Path.Combine(Path.GetTempPath(), "MDFilter_Update_" + safeTag + ".exe");

            try
            {
                if (File.Exists(tempExe)) File.Delete(tempExe);

                WebClient wc = new WebClient();
                wc.Headers.Add("User-Agent", "MD-Filter-Updater");
                wc.DownloadProgressChanged += (s, e) =>
                {
                    if (onProgress != null) onProgress(e.ProgressPercentage);
                };
                wc.DownloadFileCompleted += (s, e) =>
                {
                    try { wc.Dispose(); } catch { }
                    if (e.Cancelled || e.Error != null)
                    {
                        try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
                        if (onError != null) onError("下载失败，请检查网络连接");
                        return;
                    }

                    if (!ValidatePeExecutable(tempExe))
                    {
                        try { if (File.Exists(tempExe)) File.Delete(tempExe); } catch { }
                        if (onError != null) onError("下载文件校验失败，已中止安装");
                        return;
                    }

                    try
                    {
                        LaunchHotSwapScript(tempExe, Application.ExecutablePath, Process.GetCurrentProcess().Id);
                        if (onReadyToExit != null) onReadyToExit();
                    }
                    catch (Exception ex)
                    {
                        if (onError != null) onError("启动热更新失败：" + ex.Message);
                    }
                };
                wc.DownloadFileAsync(new Uri(downloadUrl), tempExe);
            }
            catch (Exception ex)
            {
                if (onError != null) onError("无法开始下载：" + ex.Message);
            }
        }

        private static bool ValidatePeExecutable(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists || fi.Length < 100 * 1024) return false;
                byte[] hdr = new byte[2];
                using (FileStream fs = File.OpenRead(path))
                {
                    if (fs.Read(hdr, 0, 2) < 2) return false;
                }
                return hdr[0] == (byte)'M' && hdr[1] == (byte)'Z';
            }
            catch { return false; }
        }

        private static void LaunchHotSwapScript(string newExePath, string targetExePath, int currentPid)
        {
            string batPath = Path.Combine(Path.GetTempPath(), "md_filter_hotswap_" + currentPid + ".cmd");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine(":waitloop");
            sb.AppendLine("tasklist /FI \"PID eq " + currentPid + "\" 2>nul | find \"" + currentPid + "\" >nul");
            sb.AppendLine("if not errorlevel 1 (");
            sb.AppendLine("    timeout /t 1 /nobreak >nul");
            sb.AppendLine("    goto waitloop");
            sb.AppendLine(")");
            sb.AppendLine("set /a tries=0");
            sb.AppendLine(":copyloop");
            sb.AppendLine("copy /y \"" + newExePath + "\" \"" + targetExePath + "\" >nul 2>&1");
            sb.AppendLine("if errorlevel 1 (");
            sb.AppendLine("    set /a tries+=1");
            sb.AppendLine("    if %tries% LSS 10 (");
            sb.AppendLine("        timeout /t 1 /nobreak >nul");
            sb.AppendLine("        goto copyloop");
            sb.AppendLine("    )");
            sb.AppendLine(")");
            sb.AppendLine("del /f /q \"" + newExePath + "\" >nul 2>&1");
            sb.AppendLine("start \"\" \"" + targetExePath + "\"");
            sb.AppendLine("del /f /q \"%~f0\" >nul 2>&1");

            File.WriteAllText(batPath, sb.ToString(), new UTF8Encoding(false));

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "cmd.exe";
            psi.Arguments = "/c \"" + batPath + "\"";
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(psi);
        }

        private static int CompareMajorMinorBuild(Version a, Version b)
        {
            if (a.Major != b.Major) return a.Major.CompareTo(b.Major);
            if (a.Minor != b.Minor) return a.Minor.CompareTo(b.Minor);
            int ab = a.Build < 0 ? 0 : a.Build;
            int bb = b.Build < 0 ? 0 : b.Build;
            return ab.CompareTo(bb);
        }

        private static Version ParseVersion(string tag)
        {
            try
            {
                string clean = tag.Trim().TrimStart('v', 'V');
                int dash = clean.IndexOf('-');
                if (dash > 0) clean = clean.Substring(0, dash);
                string[] parts = clean.Split('.');
                int maj = parts.Length > 0 ? int.Parse(parts[0]) : 0;
                int min = parts.Length > 1 ? int.Parse(parts[1]) : 0;
                int bld = parts.Length > 2 ? int.Parse(parts[2]) : 0;
                return new Version(maj, min, bld, 0);
            }
            catch { return null; }
        }

        private static string ExtractJsonString(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
            if (!m.Success) return "";
            return UnescapeJson(m.Groups[1].Value);
        }

        private static string ExtractExeDownloadUrl(string json)
        {
            MatchCollection mc = Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
            foreach (Match m in mc)
            {
                string url = UnescapeJson(m.Groups[1].Value);
                if (url.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return url;
            }
            return "";
        }

        private static string UnescapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\r\\n", "\n").Replace("\\n", "\n").Replace("\\t", " ").Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        private static string ExtractFirstLine(string body)
        {
            if (string.IsNullOrEmpty(body)) return "";
            foreach (string raw in body.Split('\n'))
            {
                string line = raw.Trim().TrimStart('#', '-', '*', ' ');
                if (line.Length >= 4 && !line.StartsWith("MD Filter", StringComparison.OrdinalIgnoreCase) && !line.StartsWith("更新内容"))
                    return line.Length > 42 ? line.Substring(0, 42) + "..." : line;
            }
            return "";
        }
    }
}
