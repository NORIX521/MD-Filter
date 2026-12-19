using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace GameFilterStudio
{
    public enum FilterStyleMode
    {
        Normal = 0,
        Cinema = 1,
        NightVision = 2,
        WarmEyeCare = 3
    }

    public enum CrosshairStyle
    {
        Cross = 0,
        Dot = 1,
        CrossDot = 2,
        TShape = 3,
        Circle = 4
    }

    public enum AppThemeMode
    {
        FollowSystem = 0,
        Light = 1,
        Dark = 2
    }

    public class FilterParams
    {
        public string Name;
        public string Description;
        public bool IsBuiltIn;

        // Basic (Magnification 5x5 Matrix + Gamma)
        public double Brightness;     // -0.50 to +0.50 (default 0.0)
        public double Contrast;       //  0.50 to  1.80 (default 1.0)
        public double Saturation;     //  0.00 to  2.20 (default 1.0)
        public double Gamma;          //  0.50 to  2.20 (default 1.0)

        // Tone / HDR / Levels (256-point Hardware Gamma LUT)
        public double ShadowLift;     // -0.50 to +1.00 (default 0.0)
        public double HighlightRoll;  // -0.50 to +0.80 (default 0.0)
        public double SCurve;         //  0.00 to  1.00 (default 0.0)
        public double BlackLevel;     //  0.00 to  0.25 (default 0.0)
        public double WhiteLevel;     //  0.75 to  1.00 (default 1.0)

        // Color Balance + RGB Gain (Magnification 5x5 Matrix)
        public double Temperature;    // -1.00 to +1.00 (default 0.0)
        public double Tint;           // -1.00 to +1.00 (default 0.0)
        public double Hue;            // -180  to +180  (default 0.0)
        public double RedGain;        //  0.50 to  1.50 (default 1.0)
        public double GreenGain;      //  0.50 to  1.50 (default 1.0)
        public double BlueGain;       //  0.50 to  1.50 (default 1.0)
        public FilterStyleMode Style; // Normal / Cinema / NightVision / WarmEyeCare

        // For ReShade .ini export (CAS.fx)
        public double Sharpen;        //  0.00 to  1.00 (default 0.40)

        public FilterParams()
        {
            ResetToDefault();
        }

        public void ResetToDefault()
        {
            Brightness = 0.0;
            Contrast = 1.0;
            Saturation = 1.0;
            Gamma = 1.0;
            ShadowLift = 0.0;
            HighlightRoll = 0.0;
            SCurve = 0.0;
            BlackLevel = 0.0;
            WhiteLevel = 1.0;
            Temperature = 0.0;
            Tint = 0.0;
            Hue = 0.0;
            RedGain = 1.0;
            GreenGain = 1.0;
            BlueGain = 1.0;
            Style = FilterStyleMode.Normal;
            Sharpen = 0.40;
        }

        public FilterParams Clone(string newName, bool builtIn)
        {
            FilterParams p = new FilterParams();
            p.Name = newName;
            p.Description = this.Description;
            p.IsBuiltIn = builtIn;
            p.Brightness = this.Brightness;
            p.Contrast = this.Contrast;
            p.Saturation = this.Saturation;
            p.Gamma = this.Gamma;
            p.ShadowLift = this.ShadowLift;
            p.HighlightRoll = this.HighlightRoll;
            p.SCurve = this.SCurve;
            p.BlackLevel = this.BlackLevel;
            p.WhiteLevel = this.WhiteLevel;
            p.Temperature = this.Temperature;
            p.Tint = this.Tint;
            p.Hue = this.Hue;
            p.RedGain = this.RedGain;
            p.GreenGain = this.GreenGain;
            p.BlueGain = this.BlueGain;
            p.Style = this.Style;
            p.Sharpen = this.Sharpen;
            return p;
        }

        public bool IsIdentity()
        {
            return Math.Abs(Brightness) < 0.001
                && Math.Abs(Contrast - 1.0) < 0.001
                && Math.Abs(Saturation - 1.0) < 0.001
                && Math.Abs(Gamma - 1.0) < 0.001
                && Math.Abs(ShadowLift) < 0.001
                && Math.Abs(HighlightRoll) < 0.001
                && Math.Abs(SCurve) < 0.001
                && Math.Abs(BlackLevel) < 0.001
                && Math.Abs(WhiteLevel - 1.0) < 0.001
                && Math.Abs(Temperature) < 0.001
                && Math.Abs(Tint) < 0.001
                && Math.Abs(Hue) < 0.1
                && Math.Abs(RedGain - 1.0) < 0.001
                && Math.Abs(GreenGain - 1.0) < 0.001
                && Math.Abs(BlueGain - 1.0) < 0.001
                && Style == FilterStyleMode.Normal;
        }
    }

    public class GameBinding
    {
        public string ProcessName; // without .exe, lowercase or display name
        public string PresetName;
        public bool Enabled;

        public GameBinding(string proc, string preset, bool enabled)
        {
            ProcessName = proc;
            PresetName = preset;
            Enabled = enabled;
        }
    }

    public class AppSettings
    {
        public string LastPresetName = "推荐默认";
        public bool FilterEnabled = true;
        public bool AutoGameSwitch = true;
        public bool AutoRestoreOnDesktop = true;
        public bool KeepActiveWhileGameRunning = true;
        public bool ShowOsdToast = true;
        public AppThemeMode ThemeMode = AppThemeMode.FollowSystem;

        // Crosshair settings
        public bool CrosshairEnabled = false;
        public CrosshairStyle CrosshairType = CrosshairStyle.CrossDot;
        public int CrosshairSize = 10;
        public int CrosshairThickness = 2;
        public int CrosshairGap = 4;
        public int CrosshairOpacity = 90; // 20..100
        public Color CrosshairColor = Color.FromArgb(0, 255, 170);

        public static string GetAppDataDir()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "GameFilterStudio");
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            return dir;
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            string path = Path.Combine(GetAppDataDir(), "settings.ini");
            if (!File.Exists(path)) return s;

            try
            {
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq <= 0 || line.StartsWith("#")) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    int iv;
                    bool bv;
                    if (k == "LastPresetName") s.LastPresetName = v;
                    else if (k == "FilterEnabled" && bool.TryParse(v, out bv)) s.FilterEnabled = bv;
                    else if (k == "AutoGameSwitch" && bool.TryParse(v, out bv)) s.AutoGameSwitch = bv;
                    else if (k == "AutoRestoreOnDesktop" && bool.TryParse(v, out bv)) s.AutoRestoreOnDesktop = bv;
                    else if (k == "KeepActiveWhileGameRunning" && bool.TryParse(v, out bv)) s.KeepActiveWhileGameRunning = bv;
                    else if (k == "ShowOsdToast" && bool.TryParse(v, out bv)) s.ShowOsdToast = bv;
                    else if (k == "ThemeMode" && int.TryParse(v, out iv) && Enum.IsDefined(typeof(AppThemeMode), iv)) s.ThemeMode = (AppThemeMode)iv;
                    else if (k == "CrosshairEnabled" && bool.TryParse(v, out bv)) s.CrosshairEnabled = bv;
                    else if (k == "CrosshairType" && int.TryParse(v, out iv) && Enum.IsDefined(typeof(CrosshairStyle), iv)) s.CrosshairType = (CrosshairStyle)iv;
                    else if (k == "CrosshairSize" && int.TryParse(v, out iv)) s.CrosshairSize = Math.Max(4, Math.Min(36, iv));
                    else if (k == "CrosshairThickness" && int.TryParse(v, out iv)) s.CrosshairThickness = Math.Max(1, Math.Min(6, iv));
                    else if (k == "CrosshairGap" && int.TryParse(v, out iv)) s.CrosshairGap = Math.Max(0, Math.Min(16, iv));
                    else if (k == "CrosshairOpacity" && int.TryParse(v, out iv)) s.CrosshairOpacity = Math.Max(20, Math.Min(100, iv));
                    else if (k == "CrosshairColor" && int.TryParse(v, out iv)) s.CrosshairColor = Color.FromArgb(iv);
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                string path = Path.Combine(GetAppDataDir(), "settings.ini");
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# GameFilter Studio Settings");
                sb.AppendLine("LastPresetName=" + LastPresetName);
                sb.AppendLine("FilterEnabled=" + FilterEnabled.ToString());
                sb.AppendLine("AutoGameSwitch=" + AutoGameSwitch.ToString());
                sb.AppendLine("AutoRestoreOnDesktop=" + AutoRestoreOnDesktop.ToString());
                sb.AppendLine("KeepActiveWhileGameRunning=" + KeepActiveWhileGameRunning.ToString());
                sb.AppendLine("ShowOsdToast=" + ShowOsdToast.ToString());
                sb.AppendLine("ThemeMode=" + ((int)ThemeMode).ToString());
                sb.AppendLine("CrosshairEnabled=" + CrosshairEnabled.ToString());
                sb.AppendLine("CrosshairType=" + ((int)CrosshairType).ToString());
                sb.AppendLine("CrosshairSize=" + CrosshairSize.ToString());
                sb.AppendLine("CrosshairThickness=" + CrosshairThickness.ToString());
                sb.AppendLine("CrosshairGap=" + CrosshairGap.ToString());
                sb.AppendLine("CrosshairOpacity=" + CrosshairOpacity.ToString());
                sb.AppendLine("CrosshairColor=" + CrosshairColor.ToArgb().ToString());
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }

    public static class PresetManager
    {
        public static List<FilterParams> GetBuiltInPresets()
        {
            List<FilterParams> list = new List<FilterParams>();

            FilterParams def = new FilterParams();
            def.Name = "默认还原";
            def.Description = "显示器原生色彩，不做任何干预";
            def.IsBuiltIn = true;
            def.Sharpen = 0.0;
            list.Add(def);

            FilterParams maoduDef = new FilterParams();
            maoduDef.Name = "推荐默认";
            maoduDef.Description = "作者精选默认方案，冷冽通透、控高光提暗部";
            maoduDef.IsBuiltIn = true;
            maoduDef.Brightness = 0.0000;
            maoduDef.Contrast = 1.3091;
            maoduDef.Saturation = 1.6159;
            maoduDef.Gamma = 1.1168;
            maoduDef.ShadowLift = 0.5575;
            maoduDef.HighlightRoll = 0.7600;
            maoduDef.SCurve = 0.6077;
            maoduDef.BlackLevel = 0.0192;
            maoduDef.WhiteLevel = 1.0000;
            maoduDef.Temperature = -0.1681;
            maoduDef.Tint = 0.0000;
            maoduDef.RedGain = 1.0000;
            maoduDef.GreenGain = 1.0000;
            maoduDef.BlueGain = 1.0000;
            maoduDef.Style = FilterStyleMode.Normal;
            maoduDef.Sharpen = 0.7400;
            list.Add(maoduDef);

            FilterParams ultraClear = new FilterParams();
            ultraClear.Name = "极清通透";
            ultraClear.Description = "RAW 分区去雾控雪光，暗部不死黑";
            ultraClear.IsBuiltIn = true;
            ultraClear.Brightness = -0.01;
            ultraClear.Contrast = 1.44;
            ultraClear.Saturation = 1.42;
            ultraClear.Gamma = 0.99;
            ultraClear.ShadowLift = 0.36;
            ultraClear.HighlightRoll = 0.76;
            ultraClear.BlackLevel = 0.00;
            ultraClear.SCurve = 0.26;
            ultraClear.Temperature = -0.05;
            ultraClear.Sharpen = 0.74;
            list.Add(ultraClear);

            FilterParams aiBalanced = new FilterParams();
            aiBalanced.Name = "AI均衡";
            aiBalanced.Description = "全场景自适应均衡，自然耐看";
            aiBalanced.IsBuiltIn = true;
            aiBalanced.Brightness = 0.00;
            aiBalanced.Contrast = 1.24;
            aiBalanced.Saturation = 1.22;
            aiBalanced.Gamma = 1.06;
            aiBalanced.ShadowLift = 0.24;
            aiBalanced.HighlightRoll = 0.45;
            aiBalanced.SCurve = 0.16;
            aiBalanced.BlackLevel = 0.00;
            aiBalanced.Temperature = -0.03;
            aiBalanced.Sharpen = 0.58;
            list.Add(aiBalanced);

            FilterParams vivid = new FilterParams();
            vivid.Name = "鲜艳";
            vivid.Description = "强化电竞色彩辨识，人物更醒目";
            vivid.IsBuiltIn = true;
            vivid.Brightness = 0.00;
            vivid.Contrast = 1.10;
            vivid.Saturation = 1.42;
            vivid.Gamma = 1.00;
            vivid.ShadowLift = 0.08;
            vivid.HighlightRoll = 0.22;
            vivid.SCurve = 0.18;
            vivid.BlackLevel = 0.015;
            vivid.Sharpen = 0.55;
            list.Add(vivid);

            FilterParams soft = new FilterParams();
            soft.Name = "柔和";
            soft.Description = "低蓝光暖调护眼，适合长时间游玩";
            soft.IsBuiltIn = true;
            soft.Brightness = -0.04;
            soft.Contrast = 0.96;
            soft.Saturation = 0.94;
            soft.Gamma = 0.96;
            soft.ShadowLift = 0.06;
            soft.HighlightRoll = 0.36;
            soft.Temperature = 0.22;
            soft.Style = FilterStyleMode.WarmEyeCare;
            soft.Sharpen = 0.22;
            list.Add(soft);

            FilterParams highlight = new FilterParams();
            highlight.Name = "高亮";
            highlight.Description = "明快提亮且稳住黑场，拒绝发灰";
            highlight.IsBuiltIn = true;
            highlight.Brightness = 0.04;
            highlight.Contrast = 1.08;
            highlight.Saturation = 1.18;
            highlight.Gamma = 1.14;
            highlight.ShadowLift = 0.26;
            highlight.HighlightRoll = 0.24;
            highlight.BlackLevel = 0.015;
            highlight.SCurve = 0.12;
            highlight.Temperature = -0.03;
            highlight.Sharpen = 0.55;
            list.Add(highlight);

            FilterParams movie = new FilterParams();
            movie.Name = "电影";
            movie.Description = "影院胶片对比与青橙光影氛围";
            movie.IsBuiltIn = true;
            movie.Brightness = -0.03;
            movie.Contrast = 1.16;
            movie.Saturation = 1.14;
            movie.Gamma = 0.92;
            movie.SCurve = 0.45;
            movie.BlackLevel = 0.035;
            movie.HighlightRoll = 0.24;
            movie.Style = FilterStyleMode.Cinema;
            movie.Sharpen = 0.36;
            list.Add(movie);

            FilterParams clear = new FilterParams();
            clear.Name = "明晰";
            clear.Description = "强去灰通透感，远景轮廓更利落";
            clear.IsBuiltIn = true;
            clear.Brightness = -0.02;
            clear.Contrast = 1.18;
            clear.Saturation = 1.16;
            clear.Gamma = 0.96;
            clear.BlackLevel = 0.035;
            clear.ShadowLift = 0.05;
            clear.HighlightRoll = 0.28;
            clear.SCurve = 0.28;
            clear.Temperature = -0.05;
            clear.Sharpen = 0.72;
            list.Add(clear);

            FilterParams antiGlare = new FilterParams();
            antiGlare.Name = "防眩光";
            antiGlare.Description = "强力压制雪地与强光反光不刺眼";
            antiGlare.IsBuiltIn = true;
            antiGlare.Brightness = -0.07;
            antiGlare.Contrast = 1.06;
            antiGlare.Saturation = 1.08;
            antiGlare.Gamma = 0.92;
            antiGlare.ShadowLift = 0.08;
            antiGlare.HighlightRoll = 0.68;
            antiGlare.BlackLevel = 0.015;
            antiGlare.Temperature = 0.12;
            antiGlare.BlueGain = 0.94;
            antiGlare.Sharpen = 0.45;
            list.Add(antiGlare);

            FilterParams highSat = new FilterParams();
            highSat.Name = "高饱和度";
            highSat.Description = "浓郁色彩视觉冲击，二次元与竞技";
            highSat.IsBuiltIn = true;
            highSat.Brightness = -0.01;
            highSat.Contrast = 1.12;
            highSat.Saturation = 1.68;
            highSat.Gamma = 0.98;
            highSat.BlackLevel = 0.015;
            highSat.HighlightRoll = 0.22;
            highSat.SCurve = 0.22;
            highSat.Sharpen = 0.50;
            list.Add(highSat);

            FilterParams sharpVivid = new FilterParams();
            sharpVivid.Name = "鲜明";
            sharpVivid.Description = "立体清晰与鲜活色彩兼顾";
            sharpVivid.IsBuiltIn = true;
            sharpVivid.Brightness = 0.00;
            sharpVivid.Contrast = 1.14;
            sharpVivid.Saturation = 1.32;
            sharpVivid.Gamma = 1.01;
            sharpVivid.ShadowLift = 0.12;
            sharpVivid.HighlightRoll = 0.26;
            sharpVivid.BlackLevel = 0.02;
            sharpVivid.SCurve = 0.24;
            sharpVivid.Sharpen = 0.64;
            list.Add(sharpVivid);

            FilterParams day = new FilterParams();
            day.Name = "白天";
            day.Description = "室外强光优化，清爽微冷不发白";
            day.IsBuiltIn = true;
            day.Brightness = -0.02;
            day.Contrast = 1.28;
            day.Saturation = 1.20;
            day.Gamma = 1.04;
            day.ShadowLift = 0.22;
            day.HighlightRoll = 0.56;
            day.BlackLevel = 0.00;
            day.SCurve = 0.18;
            day.Temperature = -0.05;
            day.Sharpen = 0.68;
            list.Add(day);

            FilterParams night = new FilterParams();
            night.Name = "夜晚";
            night.Description = "极暗角落洞察，同时压制灯光过曝";
            night.IsBuiltIn = true;
            night.Brightness = 0.04;
            night.Contrast = 1.06;
            night.Saturation = 1.18;
            night.Gamma = 1.24;
            night.ShadowLift = 0.58;
            night.HighlightRoll = 0.48;
            night.BlackLevel = 0.005;
            night.SCurve = 0.08;
            night.Temperature = -0.02;
            night.Sharpen = 0.68;
            list.Add(night);

            FilterParams x01 = new FilterParams();
            x01.Name = "X01专用";
            x01.Description = "X01 专用高对比冷色预设";
            x01.IsBuiltIn = true;
            x01.Style = (FilterStyleMode)0;
            x01.Brightness = 0.0634;
            x01.Contrast = 1.5027;
            x01.Saturation = 1.6761;
            x01.Gamma = 1.0885;
            x01.ShadowLift = 0.8289;
            x01.HighlightRoll = 0.9000;
            x01.SCurve = 1.0000;
            x01.BlackLevel = 0.0133;
            x01.WhiteLevel = 1.0000;
            x01.Temperature = -0.1681;
            x01.Tint = 0.0000;
            x01.Hue = 0.00;
            x01.RedGain = 1.0000;
            x01.GreenGain = 1.0000;
            x01.BlueGain = 1.0000;
            x01.Sharpen = 0.7400;
            list.Add(x01);

            return list;
        }

        public static List<GameBinding> GetDefaultGameBindings()
        {
            List<GameBinding> list = new List<GameBinding>();
            list.Add(new GameBinding("EscapeFromTarkov", "夜晚", true));
            list.Add(new GameBinding("VALORANT-Win64-Shipping", "鲜艳", true));
            list.Add(new GameBinding("cs2", "鲜艳", true));
            list.Add(new GameBinding("r5apex", "鲜明", true));
            list.Add(new GameBinding("cod", "极清通透", true));
            list.Add(new GameBinding("NarakaBladepoint", "白天", true));
            list.Add(new GameBinding("RainbowSix", "明晰", true));
            list.Add(new GameBinding("TslGame", "AI均衡", true));
            list.Add(new GameBinding("DeltaForceClient-Win64-Shipping", "白天", true));
            list.Add(new GameBinding("Cyberpunk2077", "AI均衡", true));
            list.Add(new GameBinding("eldenring", "夜晚", true));
            list.Add(new GameBinding("RDR2", "白天", true));
            return list;
        }

        public static List<GameBinding> LoadGameBindings(string filePath)
        {
            if (!File.Exists(filePath))
                return GetDefaultGameBindings();

            List<GameBinding> list = new List<GameBinding>();
            try
            {
                foreach (string raw in File.ReadAllLines(filePath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    string[] parts = line.Split('|');
                    if (parts.Length >= 3)
                    {
                        bool en = true;
                        bool.TryParse(parts[2].Trim(), out en);
                        list.Add(new GameBinding(parts[0].Trim(), parts[1].Trim(), en));
                    }
                }
            }
            catch { }
            return list;
        }

        public static void SaveGameBindings(string filePath, List<GameBinding> bindings)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# ProcessName|PresetName|Enabled");
            foreach (GameBinding b in bindings)
            {
                sb.AppendLine(b.ProcessName + "|" + b.PresetName + "|" + b.Enabled.ToString());
            }
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        public static List<FilterParams> LoadCustomPresets(string filePath)
        {
            List<FilterParams> result = new List<FilterParams>();
            if (!File.Exists(filePath)) return result;

            try
            {
                string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
                FilterParams current = null;
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";"))
                        continue;

                    if (line.StartsWith("[") && line.EndsWith("]"))
                    {
                        string name = line.Substring(1, line.Length - 2).Trim();
                        if (name.Length > 0)
                        {
                            current = new FilterParams();
                            current.Name = name;
                            current.IsBuiltIn = false;
                            result.Add(current);
                        }
                        continue;
                    }

                    if (current != null)
                    {
                        int eq = line.IndexOf('=');
                        if (eq > 0)
                        {
                            string key = line.Substring(0, eq).Trim();
                            string val = line.Substring(eq + 1).Trim();
                            double d;
                            int iv;
                            if (key == "Style" && int.TryParse(val, out iv))
                            {
                                if (Enum.IsDefined(typeof(FilterStyleMode), iv))
                                    current.Style = (FilterStyleMode)iv;
                            }
                            else if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                            {
                                if (key == "Brightness") current.Brightness = d;
                                else if (key == "Contrast") current.Contrast = d;
                                else if (key == "Saturation") current.Saturation = d;
                                else if (key == "Gamma") current.Gamma = d;
                                else if (key == "ShadowLift") current.ShadowLift = d;
                                else if (key == "HighlightRoll") current.HighlightRoll = d;
                                else if (key == "SCurve") current.SCurve = d;
                                else if (key == "BlackLevel") current.BlackLevel = d;
                                else if (key == "WhiteLevel") current.WhiteLevel = d;
                                else if (key == "Temperature") current.Temperature = d;
                                else if (key == "Tint") current.Tint = d;
                                else if (key == "Hue") current.Hue = d;
                                else if (key == "RedGain") current.RedGain = d;
                                else if (key == "GreenGain") current.GreenGain = d;
                                else if (key == "BlueGain") current.BlueGain = d;
                                else if (key == "Sharpen") current.Sharpen = d;
                            }
                        }
                    }
                }
            }
            catch { }

            return result;
        }

        public static void SaveCustomPresets(string filePath, List<FilterParams> allPresets)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# GameFilter Studio Custom Presets");
            foreach (FilterParams p in allPresets)
            {
                if (p.IsBuiltIn) continue;
                sb.AppendLine();
                sb.AppendLine("[" + p.Name + "]");
                sb.AppendLine("Brightness=" + p.Brightness.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("Contrast=" + p.Contrast.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("Saturation=" + p.Saturation.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("Gamma=" + p.Gamma.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("ShadowLift=" + p.ShadowLift.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("HighlightRoll=" + p.HighlightRoll.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("SCurve=" + p.SCurve.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("BlackLevel=" + p.BlackLevel.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("WhiteLevel=" + p.WhiteLevel.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("Temperature=" + p.Temperature.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("Tint=" + p.Tint.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("Hue=" + p.Hue.ToString("F2", CultureInfo.InvariantCulture));
                sb.AppendLine("RedGain=" + p.RedGain.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("GreenGain=" + p.GreenGain.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("BlueGain=" + p.BlueGain.ToString("F4", CultureInfo.InvariantCulture));
                sb.AppendLine("Style=" + ((int)p.Style).ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Sharpen=" + p.Sharpen.ToString("F4", CultureInfo.InvariantCulture));
            }
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        public static void ExportReShadeIni(string filePath, FilterParams p)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            double hdrPower = Math.Max(0.8, Math.Min(2.0, 1.30 - p.ShadowLift * 0.35 + p.SCurve * 0.25));
            double colorStrength = Math.Max(0.0, Math.Min(1.0, (p.Saturation - 0.8) * 0.6));
            double techBright = Math.Max(0.5, Math.Min(1.5, 1.0 + p.Brightness));
            double techSat = Math.Max(0.0, Math.Min(1.5, p.Saturation));
            int blackPt = (int)Math.Round(p.BlackLevel * 255.0);
            int whitePt = (int)Math.Round(p.WhiteLevel * 255.0);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("PreprocessorDefinitions=");
            sb.AppendLine("Techniques=ContrastAdaptiveSharpen@CAS.fx,HDR@FakeHDR.fx,Technicolor2@Technicolor2.fx,Levels@Levels.fx");
            sb.AppendLine("TechniqueSorting=ContrastAdaptiveSharpen@CAS.fx,HDR@FakeHDR.fx,Technicolor2@Technicolor2.fx,Levels@Levels.fx");
            sb.AppendLine();
            sb.AppendLine("[CAS.fx]");
            sb.AppendLine("Contrast=" + Math.Max(0.0, Math.Min(1.0, (p.Contrast - 0.8) * 0.5)).ToString("F6", inv));
            sb.AppendLine("Sharpening=" + Math.Max(0.0, Math.Min(1.0, p.Sharpen)).ToString("F6", inv));
            sb.AppendLine();
            sb.AppendLine("[FakeHDR.fx]");
            sb.AppendLine("HDRPower=" + hdrPower.ToString("F6", inv));
            sb.AppendLine("radius1=0.793000");
            sb.AppendLine("radius2=0.870000");
            sb.AppendLine();
            sb.AppendLine("[Technicolor2.fx]");
            sb.AppendLine("Brightness=" + techBright.ToString("F6", inv));
            sb.AppendLine("ColorStrength=" + colorStrength.ToString("F6", inv));
            sb.AppendLine("Saturation=" + techSat.ToString("F6", inv));
            sb.AppendLine("Strength=" + Math.Max(0.0, Math.Min(1.0, Math.Abs(p.Saturation - 1.0) + 0.25)).ToString("F6", inv));
            sb.AppendLine();
            sb.AppendLine("[Levels.fx]");
            sb.AppendLine("BlackPoint=" + blackPt.ToString(inv));
            sb.AppendLine("WhitePoint=" + whitePt.ToString(inv));
            sb.AppendLine("HighlightClipping=0");

            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        /// <summary>
        /// Exports a standard 17x17x17 3D LUT (.cube) usable in OBS Studio, DaVinci Resolve, Premiere, etc.
        /// </summary>
        public static void ExportCubeLut(string filePath, FilterParams p)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            const int size = 17;
            float[,] mat = FilterEngine.BuildColorMatrix(p);

            StringBuilder sb = new StringBuilder(size * size * size * 28);
            sb.AppendLine("# Created by GameFilter Studio 2.0");
            sb.AppendLine("TITLE \"" + (string.IsNullOrEmpty(p.Name) ? "CustomFilter" : p.Name.Replace("\"", "")) + "\"");
            sb.AppendLine("LUT_3D_SIZE " + size.ToString(inv));
            sb.AppendLine("DOMAIN_MIN 0.0 0.0 0.0");
            sb.AppendLine("DOMAIN_MAX 1.0 1.0 1.0");

            for (int b = 0; b < size; b++)
            {
                double bv = FilterEngine.EvaluateToneCurve(b / (double)(size - 1), p);
                for (int g = 0; g < size; g++)
                {
                    double gv = FilterEngine.EvaluateToneCurve(g / (double)(size - 1), p);
                    for (int r = 0; r < size; r++)
                    {
                        double rv = FilterEngine.EvaluateToneCurve(r / (double)(size - 1), p);

                        double nr = Math.Max(0.0, Math.Min(1.0, rv * mat[0, 0] + gv * mat[1, 0] + bv * mat[2, 0] + mat[4, 0]));
                        double ng = Math.Max(0.0, Math.Min(1.0, rv * mat[0, 1] + gv * mat[1, 1] + bv * mat[2, 1] + mat[4, 1]));
                        double nb = Math.Max(0.0, Math.Min(1.0, rv * mat[0, 2] + gv * mat[1, 2] + bv * mat[2, 2] + mat[4, 2]));

                        sb.AppendLine(string.Format(inv, "{0:F6} {1:F6} {2:F6}", nr, ng, nb));
                    }
                }
            }

            File.WriteAllText(filePath, sb.ToString(), Encoding.ASCII);
        }

        /// <summary>
        /// Encodes current filter parameters into a compact MD4 share code for 1-click sharing with friends.
        /// </summary>
        public static string EncodeShareCode(FilterParams p)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            string payload = string.Format(inv,
                "{0:F3}|{1:F3}|{2:F3}|{3:F3}|{4:F3}|{5:F3}|{6:F3}|{7:F3}|{8:F3}|{9:F3}|{10:F3}|{11:F3}|{12:F3}|{13:F3}|{14}|{15}",
                p.Brightness, p.Contrast, p.Saturation, p.Gamma,
                p.ShadowLift, p.HighlightRoll, p.SCurve, p.BlackLevel, p.WhiteLevel,
                p.Temperature, p.Tint, p.RedGain, p.GreenGain, p.BlueGain,
                (int)p.Style, string.IsNullOrEmpty(p.Name) ? "分享滤镜" : p.Name.Replace("|", ""));
            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            return "MD4-" + Convert.ToBase64String(bytes);
        }

        public static bool TryDecodeShareCode(string code, out FilterParams result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(code)) return false;
            code = code.Trim();
            if (!code.StartsWith("MD4-", StringComparison.OrdinalIgnoreCase)) return false;

            try
            {
                byte[] bytes = Convert.FromBase64String(code.Substring(4));
                string payload = Encoding.UTF8.GetString(bytes);
                string[] parts = payload.Split('|');
                if (parts.Length < 15) return false;

                CultureInfo inv = CultureInfo.InvariantCulture;
                FilterParams p = new FilterParams();
                p.Brightness = double.Parse(parts[0], inv);
                p.Contrast = double.Parse(parts[1], inv);
                p.Saturation = double.Parse(parts[2], inv);
                p.Gamma = double.Parse(parts[3], inv);
                p.ShadowLift = double.Parse(parts[4], inv);
                p.HighlightRoll = double.Parse(parts[5], inv);
                p.SCurve = double.Parse(parts[6], inv);
                p.BlackLevel = double.Parse(parts[7], inv);
                p.WhiteLevel = double.Parse(parts[8], inv);
                p.Temperature = double.Parse(parts[9], inv);
                p.Tint = double.Parse(parts[10], inv);
                p.RedGain = double.Parse(parts[11], inv);
                p.GreenGain = double.Parse(parts[12], inv);
                p.BlueGain = double.Parse(parts[13], inv);
                int st = int.Parse(parts[14], inv);
                if (Enum.IsDefined(typeof(FilterStyleMode), st)) p.Style = (FilterStyleMode)st;
                p.Name = (parts.Length >= 16 && !string.IsNullOrWhiteSpace(parts[15])) ? parts[15].Trim() : "导入的分享滤镜";
                p.Description = "通过 MD4 分享码导入";
                p.IsBuiltIn = false;
                result = p;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
