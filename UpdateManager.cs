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
        public string Sha256;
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

        private const string PublicKey = "<RSAKeyValue><Modulus>wwil3GqtJbm22+8iTM9KWqGdqaTZuGwDKFNOtxwu9XL2yoYp79XQriyLsNrrbSbd6Nz0/rp25Yu5R0QslcmzQTLOE54+QdcXeD2TFB4BF+ibzQftSnFuxqH0RXN8UQrPIZ+nTb144MfO86C/oq6lmnXsj22Dg9X+R9cz7wprDRVUcD+kkqi2kdOl9l3cWyhEw/vuIXBDhkEDea3Jt60JrAkUKpk0g15KuGVD3zTCu+4M9P58qJxkQ1iOEAG+poA6eY6wbOr+Cn8OWlgT0H6T8Qqfw6Dmshv2x59TWwf4jT+iq/kiCiEaAL6ypz+1+mwyyqQLrSwIAqeNgEPaDO/9gSj8EXh/khcWBXKiXKiM7Sl+klOlokSu7tSNVqLeuo2HUw8Ez3mW/GrK/I+TW3PzR4H545SDWIMtCci5MBr7sW8rHjVW9qRn1PIaDfbKFbfilZdYJMv7YSe3YhWm8WbYkvqVaERVvmN7hggKN5wXbvsryd27lmzBFfEb8HUAgRBB</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        private const string Repo = "NORIX521/MD-Filter";
        private const string Proxy = "https://gh-proxy.org/";
        private const string Raw = "https://raw.githubusercontent.com/" + Repo + "/main/latest.txt";

        private static void Fetch(string url, Stream output, int limit, Action<int> progress)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "MD-Filter-Updater";
            req.Timeout = req.ReadWriteTimeout = progress == null ? 5500 : 15000;
            using (var response = req.GetResponse())
            using (Stream input = response.GetResponseStream())
            {
                byte[] buf = new byte[65536];
                int count, last = -1;
                var clock = Stopwatch.StartNew();
                while ((count = input.Read(buf, 0, buf.Length)) > 0)
                {
                    if (output.Length + count > limit || clock.Elapsed.TotalSeconds > (limit < 10000 ? 8 : 180))
                        throw new IOException();
                    output.Write(buf, 0, count);
                    if (progress != null && response.ContentLength > 0)
                    {
                        int pct = (int)(output.Length * 100 / response.ContentLength);
                        if (pct != last) progress(last = pct);
                    }
                }
            }
        }

        private static ReleaseUpdateInfo Verify(string text)
        {
            string[] fields = text.Trim().Split('|');
            if (fields.Length != 3 || !Regex.IsMatch(fields[0], @"^v\d+\.\d+\.\d+$") ||
                !Regex.IsMatch(fields[1], "^[A-F0-9]{64}$")) throw new InvalidDataException();
            using (var rsa = new System.Security.Cryptography.RSACryptoServiceProvider(
                new System.Security.Cryptography.CspParameters(24)))
            {
                rsa.PersistKeyInCsp = false;
                rsa.FromXmlString(PublicKey);
                if (!rsa.VerifyData(Encoding.ASCII.GetBytes(fields[0]+"|"+fields[1]), "SHA256",
                    Convert.FromBase64String(fields[2]))) throw new InvalidDataException();
            }
            Version version = new Version(fields[0].Substring(1));
            return new ReleaseUpdateInfo {
                LatestTag = fields[0], LatestVersion = version, Sha256 = fields[1],
                DownloadUrl = "https://github.com/" + Repo + "/releases/download/" + fields[0] + "/MD.Filter.exe",
                ReleasePageUrl = "https://github.com/" + Repo + "/releases/tag/" + fields[0],
                Summary = "版本签名已验证", HasUpdate = CompareMajorMinorBuild(version, GetCurrentVersion()) > 0
            };
        }

        private static ReleaseUpdateInfo CheckForUpdateSync()
        {
            ReleaseUpdateInfo best = null;
            foreach (string url in new [] { Raw, "https://cdn.jsdelivr.net/gh/" + Repo + "@main/latest.txt", Proxy + Raw })
            {
                try
                {
                    using (var data = new MemoryStream())
                    {
                        Fetch(url, data, 4096, null);
                        var info = Verify(Encoding.ASCII.GetString(data.ToArray()));
                        if (best == null || best.LatestVersion < info.LatestVersion) best = info;
                        if (url == Raw || info.HasUpdate) break;
                    }
                }
                catch (Exception) { }
            }
            return best ?? new ReleaseUpdateInfo { ErrorMessage = "更新线路不可用或签名无效，请稍后重试" };
        }

        public static void DownloadAndInstallAsync(string downloadUrl, string sha256,
            Action<int> onProgress, Action<string> onError, Action onReadyToExit)
        {
            ThreadPool.QueueUserWorkItem(delegate {
                foreach (string url in new [] {downloadUrl, Proxy + downloadUrl})
                {
                    string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".exe");
                    try
                    {
                        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                        using (var hash = System.Security.Cryptography.SHA256.Create())
                        {
                            Fetch(url, output, 100 * 1024 * 1024, onProgress);
                            output.Position = 0;
                            if (BitConverter.ToString(hash.ComputeHash(output)).Replace("-", "") != sha256)
                                throw new InvalidDataException();
                        }
                        if (!ValidatePeExecutable(path)) throw new InvalidDataException();
                        LaunchHotSwapScript(path, Application.ExecutablePath, Process.GetCurrentProcess().Id);
                    }
                    catch (Exception) { try { File.Delete(path); } catch { } continue; }
                    if (onReadyToExit != null) onReadyToExit();
                    return;
                }
                if (onError != null) onError("下载失败或文件校验不通过，已保留当前版本");
            });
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

    }
}

