using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GameFilterStudio
{
    /// <summary>
    /// Detects the active monitor's native refresh rate (60/120/144/240/300/360Hz)
    /// and drives micro-interactions via native DwmFlush() hardware VSync with zero-spin idle pause.
    /// </summary>
    public class AdaptiveVSyncDriver : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        }

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        [DllImport("dwmapi.dll")]
        private static extern int DwmFlush();

        private readonly Form _host;
        private readonly Action<float> _onFrame;
        private readonly ManualResetEvent _activeGate = new ManualResetEvent(false);
        private readonly Thread _thread;
        private volatile bool _disposed = false;
        private int _frameInFlight = 0;

        public int CurrentRefreshHz { get; private set; }

        public AdaptiveVSyncDriver(Form host, Action<float> onFrame)
        {
            _host = host;
            _onFrame = onFrame;
            CurrentRefreshHz = QueryMonitorRefreshHz(host);

            _thread = new Thread(VSyncLoop);
            _thread.IsBackground = true;
            _thread.Name = "AdaptiveVSyncDriver";
            _thread.Priority = ThreadPriority.AboveNormal;
            _thread.Start();
        }

        public static int QueryMonitorRefreshHz(Control ctrl)
        {
            try
            {
                string devName = null;
                if (ctrl != null && !ctrl.IsDisposed)
                {
                    Screen scr = Screen.FromControl(ctrl);
                    if (scr != null) devName = scr.DeviceName;
                }
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(devName, -1, ref dm) && dm.dmDisplayFrequency >= 30 && dm.dmDisplayFrequency <= 500)
                    return dm.dmDisplayFrequency;
            }
            catch { }
            return 60;
        }

        public void UpdateDetectedRefreshRate() { CurrentRefreshHz = QueryMonitorRefreshHz(_host); }
        public void Start() { if (!_disposed) _activeGate.Set(); }
        public void Pause() { if (!_disposed) _activeGate.Reset(); }

        private void VSyncLoop()
        {
            Stopwatch sw = Stopwatch.StartNew();
            double lastSec = sw.Elapsed.TotalSeconds;

            while (!_disposed)
            {
                _activeGate.WaitOne();
                if (_disposed) break;

                int hr = 0;
                try { hr = DwmFlush(); } catch { hr = -1; }
                if (hr != 0)
                    Thread.Sleep(Math.Max(3, 1000 / Math.Max(30, CurrentRefreshHz)));

                if (_disposed) break;

                double nowSec = sw.Elapsed.TotalSeconds;
                float dt = (float)(nowSec - lastSec);
                lastSec = nowSec;
                if (dt <= 0.0005f || dt > 0.1f)
                    dt = 1.0f / Math.Max(30, CurrentRefreshHz);

                if (Interlocked.CompareExchange(ref _frameInFlight, 1, 0) == 0)
                {
                    if (_host != null && !_host.IsDisposed && _host.IsHandleCreated)
                    {
                        float frameDt = dt;
                        try
                        {
                            _host.BeginInvoke(new Action(() =>
                            {
                                try
                                {
                                    if (!_disposed && _host.Visible && _host.WindowState != FormWindowState.Minimized)
                                        _onFrame(frameDt);
                                }
                                finally
                                {
                                    Interlocked.Exchange(ref _frameInFlight, 0);
                                }
                            }));
                        }
                        catch { Interlocked.Exchange(ref _frameInFlight, 0); }
                    }
                    else
                    {
                        Interlocked.Exchange(ref _frameInFlight, 0);
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _activeGate.Set();
            try { _thread.Join(500); } catch { }
            try { _activeGate.Close(); } catch { }
        }
    }

    public static class FontManager
    {
        [DllImport("gdi32.dll")]
        private static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, [In] ref uint pcFonts);

        private static PrivateFontCollection _pfc = new PrivateFontCollection();
        private static FontFamily _regFamily;
        private static FontFamily _boldFamily;
        private static bool _initialized = false;

        public static Font BrandTitle { get; private set; }
        public static Font HeroTitle { get; private set; }
        public static Font SectionTitle { get; private set; }
        public static Font NavTab { get; private set; }
        public static Font Button { get; private set; }
        public static Font Body { get; private set; }
        public static Font Value { get; private set; }
        public static Font Caption { get; private set; }

        public static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;

            _regFamily = LoadEmbeddedFont("GameFilterStudio.AlibabaPuHuiTi-Regular.ttf");
            _boldFamily = LoadEmbeddedFont("GameFilterStudio.AlibabaPuHuiTi-SemiBold.ttf");

            FontFamily reg = _regFamily ?? new FontFamily("Microsoft YaHei UI");
            FontFamily bold = _boldFamily ?? reg;
            FontStyle boldStyle = (_boldFamily != null) ? FontStyle.Regular : FontStyle.Bold;

            BrandTitle   = new Font(bold, 14.5f, boldStyle);
            HeroTitle    = new Font(bold, 20.0f, boldStyle);
            SectionTitle = new Font(bold, 12.2f, boldStyle);
            NavTab       = new Font(bold,  9.6f, boldStyle);
            Button       = new Font(bold,  9.0f, boldStyle);
            Body         = new Font(reg,   9.5f, FontStyle.Regular);
            Value        = new Font(bold,  9.2f, boldStyle);
            Caption      = new Font(reg,   8.2f, FontStyle.Regular);
        }

        private static FontFamily LoadEmbeddedFont(string resourceName)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream st = asm.GetManifestResourceStream(resourceName))
                {
                    if (st == null) return null;
                    byte[] data = new byte[st.Length];
                    st.Read(data, 0, data.Length);
                    IntPtr ptr = Marshal.AllocCoTaskMem(data.Length);
                    Marshal.Copy(data, 0, ptr, data.Length);
                    uint count = 0;
                    AddFontMemResourceEx(ptr, (uint)data.Length, IntPtr.Zero, ref count);
                    int before = _pfc.Families.Length;
                    _pfc.AddMemoryFont(ptr, data.Length);
                    Marshal.FreeCoTaskMem(ptr);
                    if (_pfc.Families.Length > before) return _pfc.Families[_pfc.Families.Length - 1];
                    if (_pfc.Families.Length > 0) return _pfc.Families[0];
                }
            }
            catch { }
            return null;
        }
    }

    public static class MotionCurves
    {
        public static float EaseOutQuart(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float u = 1f - t;
            return 1f - u * u * u * u;
        }
    }

    public struct Spring1D
    {
        public float Value;
        public float Velocity;
        public float Target;
        public float Stiffness;
        public float Damping;

        public Spring1D(float initial, float stiffness, float damping)
        {
            Value = initial; Target = initial; Velocity = 0f;
            Stiffness = stiffness; Damping = damping;
        }

        public bool Step(float dt)
        {
            if (Math.Abs(Value - Target) < 0.001f && Math.Abs(Velocity) < 0.01f)
            {
                if (Value != Target) { Value = Target; Velocity = 0f; return true; }
                return false;
            }
            if (dt > 0.033f) dt = 0.033f;
            float force = -Stiffness * (Value - Target) - Damping * Velocity;
            Velocity += force * dt;
            Value += Velocity * dt;
            return true;
        }
    }

    /// <summary>
    /// Minimalist Flat Dual-Theme System (Light / Dark, auto-synced with Windows System Theme).
    /// Solid opaque flat surfaces eliminate all WinForms transparent-control flicker!
    /// </summary>
    public static class LiquidTheme
    {
        public static bool IsDark { get; private set; }

        public static Action WakeVSync;
        public static void RequestFrame()
        {
            Action w = WakeVSync;
            if (w != null) w();
        }

        public static Color BgCanvas;
        public static Color BgSidebar;
        public static Color BgCard;
        public static Color BgSurface;
        public static Color BorderHairline;
        public static Color BorderTopSheen;

        public static Color PrimaryBg;
        public static Color PrimaryHover;
        public static Color PrimaryFg;

        public static Color SecondaryBg;
        public static Color SecondaryHover;

        public static Color TextDark;
        public static Color TextSecondary;
        public static Color AccentMuted;

        public static Color TrackBg;
        public static Color TrackActive;
        public static Color ThumbBg;
        public static Color ThumbBorder;

        public static Color NavTrackBg;
        public static Color NavPillBg;
        public static Color NavPillBorder;
        public static Color NavPillFg;
        public static Color ToggleActive;

        public static Color SkyBlue { get { return PrimaryBg; } }
        public static Color BlushPink { get { return AccentMuted; } }

        static LiquidTheme()
        {
            Apply(false);
        }

        public static void Apply(bool dark)
        {
            IsDark = dark;
            if (!dark)
            {
                // Minimalist Flat Light (Crisp Alabaster + Pure White Cards + Jet-Black Accents)
                BgCanvas       = Color.FromArgb(246, 247, 249); // #F6F7F9
                BgSidebar      = Color.FromArgb(250, 250, 252); // #FAFAFC
                BgCard         = Color.FromArgb(255, 255, 255); // #FFFFFF
                BgSurface      = Color.FromArgb(244, 245, 248); // #F4F5F8
                BorderHairline = Color.FromArgb(228, 230, 235); // #E4E6EB
                BorderTopSheen = Color.FromArgb(255, 255, 255);

                PrimaryBg      = Color.FromArgb(17, 17, 19);    // #111113
                PrimaryHover   = Color.FromArgb(39, 39, 42);
                PrimaryFg      = Color.White;

                SecondaryBg    = Color.FromArgb(238, 240, 244); // #EEF0F4
                SecondaryHover = Color.FromArgb(228, 231, 237);

                TextDark       = Color.FromArgb(17, 17, 19);    // #111113
                TextSecondary  = Color.FromArgb(113, 113, 122); // #71717A
                AccentMuted    = Color.FromArgb(113, 113, 122);

                TrackBg        = Color.FromArgb(228, 230, 235);
                TrackActive    = Color.FromArgb(17, 17, 19);
                ThumbBg        = Color.White;
                ThumbBorder    = Color.FromArgb(24, 24, 27);

                NavTrackBg     = Color.FromArgb(244, 245, 248);
                NavPillBg      = Color.White;
                NavPillBorder  = Color.FromArgb(224, 226, 232);
                NavPillFg      = Color.FromArgb(17, 17, 19);
                ToggleActive   = Color.FromArgb(34, 197, 94);   // #22C55E Crisp Emerald
            }
            else
            {
                // Ember / Linear Carbon Monochrome Dark Theme (#0B0B0C + #111113 + #27272A + Top Sheen)
                BgCanvas       = Color.FromArgb(11, 11, 12);    // #0B0B0C Pure Matte Carbon
                BgSidebar      = Color.FromArgb(13, 13, 15);    // #0D0D0F Deep Sidebar Carbon
                BgCard         = Color.FromArgb(17, 17, 19);    // #111113 Neutral Graphite Card
                BgSurface      = Color.FromArgb(24, 24, 27);    // #18181B Elevated Charcoal
                BorderHairline = Color.FromArgb(39, 39, 42);    // #27272A Architectural Zinc Border
                BorderTopSheen = Color.FromArgb(62, 62, 68);    // #3E3E44 Ember 1px Top Rim Light

                PrimaryBg      = Color.FromArgb(244, 244, 245); // #F4F4F5 Crisp Monochrome White Pill
                PrimaryHover   = Color.FromArgb(224, 224, 228);
                PrimaryFg      = Color.FromArgb(11, 11, 12);

                SecondaryBg    = Color.FromArgb(28, 28, 32);    // #1C1C20
                SecondaryHover = Color.FromArgb(39, 39, 44);    // #27272C

                TextDark       = Color.FromArgb(244, 244, 245); // #F4F4F5 Pure Crisp White
                TextSecondary  = Color.FromArgb(142, 142, 147); // #8E8E93 Neutral Zinc Gray
                AccentMuted    = Color.FromArgb(161, 161, 170); // #A1A1AA

                TrackBg        = Color.FromArgb(39, 39, 42);    // #27272A
                TrackActive    = Color.FromArgb(236, 236, 240); // #ECECF0 Crisp Light Track
                ThumbBg        = Color.FromArgb(250, 250, 252);
                ThumbBorder    = Color.FromArgb(11, 11, 12);

                NavTrackBg     = Color.FromArgb(13, 13, 15);
                NavPillBg      = Color.FromArgb(34, 34, 38);    // #222226 Top-lit Metallic Graphite
                NavPillBorder  = Color.FromArgb(64, 64, 70);    // #404046 Crisp Rim
                NavPillFg      = Color.FromArgb(248, 248, 250); // #F8F8FA
                ToggleActive   = Color.FromArgb(34, 197, 94);   // #22C55E Ember Mint-Emerald
            }
        }

        public static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(r * 2f, Math.Min(w, h));
            if (d <= 0.5f) { path.AddRectangle(new RectangleF(x, y, w, h)); return path; }
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Color LerpColor(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }

    /// <summary>
    /// Double-buffered Flat Label (solid parent BackColor = ZERO erase-then-draw flicker!).
    /// </summary>
    public class SmoothLabel : Label
    {
        public SmoothLabel()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
        }
    }

    /// <summary>
    /// Minimalist Flat Rounded Card (solid BgCard + crisp 1px BorderHairline, ZERO flicker).
    /// </summary>
    public class FlatCardPanel : Panel
    {
        public float CornerRadius = 18f;

        public FlatCardPanel()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.BackColor = LiquidTheme.BgCard;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCanvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = this.Width - 1;
            int h = this.Height - 1;
            if (w <= 4 || h <= 4) return;

            using (GraphicsPath path = LiquidTheme.RoundedRect(0.5f, 0.5f, w - 1f, h - 1f, CornerRadius))
            {
                using (SolidBrush bg = new SolidBrush(LiquidTheme.BgCard))
                    g.FillPath(bg, path);
                using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                    g.DrawPath(bp, path);
                if (LiquidTheme.IsDark && w > CornerRadius * 2 + 8)
                {
                    // Ember 1px subtle top-edge specular sheen
                    using (Pen tp = new Pen(Color.FromArgb(52, 52, 58), 1f))
                        g.DrawLine(tp, CornerRadius, 0.5f, w - CornerRadius, 0.5f);
                }
            }
        }
    }

    public class WindowControlButton : Control
    {
        public int ButtonKind = 0; // 0=Minimize, 1=Maximize/Restore, 2=Close
        public bool IsMaximized = false;
        private bool _hovered = false;
        private bool _pressed = false;
        private float _hoverLerp = 0f;
        private Spring1D _scaleSpring = new Spring1D(1f, 480f, 32f);

        public WindowControlButton(bool isClose) : this(isClose ? 2 : 0) { }

        public WindowControlButton(int kind)
        {
            ButtonKind = kind;
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            this.Cursor = Cursors.Hand;
            this.Size = new Size(32, 32);
        }

        public bool StepAnimation(float dt)
        {
            bool changed = false;
            float target = _hovered ? 1f : 0f;
            if (Math.Abs(_hoverLerp - target) > 0.008f)
            {
                _hoverLerp += (target - _hoverLerp) * Math.Min(1f, dt * 16f);
                changed = true;
            }
            _scaleSpring.Target = _pressed ? 0.90f : (_hovered ? 1.05f : 1.0f);
            if (_scaleSpring.Step(dt)) changed = true;
            if (changed && this.Visible) Invalidate();
            return changed;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; LiquidTheme.RequestFrame(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; LiquidTheme.RequestFrame(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _pressed = true; LiquidTheme.RequestFrame(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; LiquidTheme.RequestFrame(); }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(this.Parent != null ? this.Parent.BackColor : LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float cx = (this.Width - 1f) / 2f;
            float cy = (this.Height - 1f) / 2f;
            float sc = Math.Max(0.84f, Math.Min(1.08f, _scaleSpring.Value));
            float rad = 14.5f * sc;

            bool isClose = (ButtonKind == 2);
            Color hoverBg = isClose ? LiquidTheme.PrimaryBg : LiquidTheme.SecondaryHover;
            Color bg = LiquidTheme.LerpColor(LiquidTheme.SecondaryBg, hoverBg, _hoverLerp);
            using (SolidBrush br = new SolidBrush(bg))
                g.FillEllipse(br, cx - rad, cy - rad, rad * 2f, rad * 2f);

            Color strokeCol = isClose
                ? LiquidTheme.LerpColor(LiquidTheme.TextDark, LiquidTheme.PrimaryFg, _hoverLerp)
                : LiquidTheme.TextDark;

            using (Pen sp = new Pen(strokeCol, 1.55f))
            {
                sp.StartCap = LineCap.Round;
                sp.EndCap = LineCap.Round;
                sp.LineJoin = LineJoin.Round;
                if (ButtonKind == 2) // Close X
                {
                    float d = 4.1f;
                    g.DrawLine(sp, cx - d, cy - d, cx + d, cy + d);
                    g.DrawLine(sp, cx + d, cy - d, cx - d, cy + d);
                }
                else if (ButtonKind == 1) // Maximize / Restore
                {
                    if (IsMaximized)
                    {
                        g.DrawRectangle(sp, cx - 4.4f, cy - 2.4f, 6.8f, 6.8f);
                        g.DrawLine(sp, cx - 2.2f, cy - 2.4f, cx - 2.2f, cy - 4.4f);
                        g.DrawLine(sp, cx - 2.2f, cy - 4.4f, cx + 4.4f, cy - 4.4f);
                        g.DrawLine(sp, cx + 4.4f, cy - 4.4f, cx + 4.4f, cy + 2.2f);
                        g.DrawLine(sp, cx + 4.4f, cy + 2.2f, cx + 2.4f, cy + 2.2f);
                    }
                    else
                    {
                        using (GraphicsPath sq = LiquidTheme.RoundedRect(cx - 4.4f, cy - 4.4f, 8.8f, 8.8f, 1.8f))
                            g.DrawPath(sp, sq);
                    }
                }
                else // Minimize —
                {
                    float d = 4.8f;
                    g.DrawLine(sp, cx - d, cy, cx + d, cy);
                }
            }
        }
    }

    public class LiquidButton : Control
    {
        public float CornerRadius = 17f;
        public bool IsPrimary = false;
        public int IconKind = 0; // 0=None, 1=Compare, 2=Reset
        private float _hoverLerp = 0f;
        private bool _hovered = false;
        private bool _pressed = false;
        private Spring1D _scaleSpring = new Spring1D(1f, 460f, 34f);

        public LiquidButton()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.Hand;
            this.Font = FontManager.Button ?? new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            this.Size = new Size(120, 34);
        }

        public bool StepAnimation(float dt)
        {
            bool changed = false;
            float target = _hovered ? 1f : 0f;
            if (Math.Abs(_hoverLerp - target) > 0.008f)
            {
                _hoverLerp += (target - _hoverLerp) * Math.Min(1f, dt * 16f);
                changed = true;
            }
            _scaleSpring.Target = _pressed ? 0.95f : (_hovered ? 1.02f : 1.0f);
            if (_scaleSpring.Step(dt)) changed = true;
            if (changed && this.Visible) Invalidate();
            return changed;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; LiquidTheme.RequestFrame(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; _pressed = false; LiquidTheme.RequestFrame(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _pressed = true; LiquidTheme.RequestFrame(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _pressed = false; LiquidTheme.RequestFrame(); }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(this.Parent != null ? this.Parent.BackColor : LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = this.Width - 1;
            int h = this.Height - 1;
            if (w <= 2 || h <= 2) return;

            float sc = Math.Max(0.92f, Math.Min(1.04f, _scaleSpring.Value));
            float dw = (w - 2) * sc;
            float dh = (h - 2) * sc;
            float ox = (w - dw) * 0.5f;
            float oy = (h - dh) * 0.5f;

            Color bgCol = IsPrimary
                ? LiquidTheme.LerpColor(LiquidTheme.PrimaryBg, LiquidTheme.PrimaryHover, _hoverLerp)
                : LiquidTheme.LerpColor(LiquidTheme.SecondaryBg, LiquidTheme.SecondaryHover, _hoverLerp);

            using (GraphicsPath path = LiquidTheme.RoundedRect(ox, oy, dw, dh, CornerRadius))
            using (SolidBrush bg = new SolidBrush(bgCol))
                g.FillPath(bg, path);

            Color fg = IsPrimary ? LiquidTheme.PrimaryFg : LiquidTheme.TextDark;
            if (IconKind > 0)
            {
                float icx = 17f;
                float icy = this.Height / 2f;
                using (Pen ip = new Pen(fg, 1.45f))
                {
                    ip.StartCap = LineCap.Round;
                    ip.EndCap = LineCap.Round;
                    if (IconKind == 1) // Split Compare icon
                    {
                        g.DrawLine(ip, icx, icy - 5.5f, icx, icy + 5.5f);
                        g.DrawRectangle(ip, icx - 5.5f, icy - 3.8f, 3.4f, 7.6f);
                        g.DrawRectangle(ip, icx + 2.1f, icy - 3.8f, 3.4f, 7.6f);
                    }
                    else if (IconKind == 2) // Circular Reset arrow
                    {
                        g.DrawArc(ip, icx - 4.8f, icy - 4.8f, 9.6f, 9.6f, -60, 290);
                        g.DrawLine(ip, icx - 5.4f, icy - 3.0f, icx - 2.6f, icy - 4.8f);
                        g.DrawLine(ip, icx - 5.4f, icy - 3.0f, icx - 5.8f, icy - 0.2f);
                    }
                }
                TextRenderer.DrawText(g, this.Text, this.Font, new Rectangle(24, 0, this.Width - 28, this.Height), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            else
            {
                TextRenderer.DrawText(g, this.Text, this.Font, new Rectangle(0, 0, this.Width, this.Height), fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }

    public class LiquidToggleSwitch : Control
    {
        private bool _checked = false;
        private Spring1D _spring = new Spring1D(0f, 440f, 30f);

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    _spring.Target = value ? 1f : 0f;
                    LiquidTheme.RequestFrame();
                    Invalidate();
                    if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public void SetCheckedQuiet(bool value)
        {
            _checked = value;
            _spring.Value = value ? 1f : 0f;
            _spring.Target = _spring.Value;
            _spring.Velocity = 0f;
            Invalidate();
        }

        public LiquidToggleSwitch()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            this.Cursor = Cursors.Hand;
            this.Size = new Size(46, 26);
        }

        public bool StepAnimation(float dt)
        {
            if (_spring.Step(dt)) { if (this.Visible) Invalidate(); return true; }
            return false;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) this.Checked = !this.Checked;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(this.Parent != null ? this.Parent.BackColor : LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = this.Width - 1;
            int h = this.Height - 1;
            float anim = Math.Max(0f, Math.Min(1f, _spring.Value));

            using (GraphicsPath pill = LiquidTheme.RoundedRect(0, 0, w, h, h / 2f))
            using (SolidBrush bg = new SolidBrush(LiquidTheme.LerpColor(LiquidTheme.TrackBg, LiquidTheme.ToggleActive, anim)))
                g.FillPath(bg, pill);

            float pad = 3f;
            float knobD = h - pad * 2f;
            float kx = pad + (w - pad * 2f - knobD) * anim;
            using (SolidBrush kb = new SolidBrush(Color.White))
                g.FillEllipse(kb, kx, pad, knobD, knobD);
        }
    }

    public class LiquidNavBar : Control
    {
        private string[] _tabs = new string[] { "滤镜", "联动", "设置", "关于" };
        private int _selectedIndex = 0;
        private int _hoverIndex = -1;
        private Spring1D _pillSpring = new Spring1D(4f, 420f, 34f);

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (value >= 0 && value < _tabs.Length)
                {
                    _selectedIndex = value;
                    UpdateTarget();
                    LiquidTheme.RequestFrame();
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public LiquidNavBar()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.Hand;
            this.Font = FontManager.NavTab ?? new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            this.Size = new Size(312, 38);
        }

        private float TabWidth { get { return (this.Width - 8f) / _tabs.Length; } }
        private void UpdateTarget() { _pillSpring.Target = 4f + _selectedIndex * TabWidth; }

        public bool StepAnimation(float dt)
        {
            if (_pillSpring.Step(dt)) { if (this.Visible) Invalidate(); return true; }
            return false;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateTarget();
            _pillSpring.Value = _pillSpring.Target;
            _pillSpring.Velocity = 0f;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = (int)((e.X - 4f) / TabWidth);
            if (idx < 0 || idx >= _tabs.Length) idx = -1;
            if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverIndex = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                int idx = (int)((e.X - 4f) / TabWidth);
                if (idx >= 0 && idx < _tabs.Length && idx != _selectedIndex)
                    this.SelectedIndex = idx;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = this.Width - 1;
            int h = this.Height - 1;

            using (GraphicsPath bgPath = LiquidTheme.RoundedRect(0, 0, w, h, 19f))
            using (SolidBrush bg = new SolidBrush(LiquidTheme.NavTrackBg))
                g.FillPath(bg, bgPath);

            float tw = TabWidth;
            float px = Math.Max(3f, Math.Min(w - tw - 3f, _pillSpring.Value));
            using (GraphicsPath pill = LiquidTheme.RoundedRect(px, 4f, tw, h - 8f, 15f))
            {
                using (SolidBrush pb = new SolidBrush(LiquidTheme.NavPillBg))
                    g.FillPath(pb, pill);
                if (LiquidTheme.IsDark)
                {
                    using (Pen pp = new Pen(LiquidTheme.NavPillBorder, 1f))
                        g.DrawPath(pp, pill);
                }
            }

            for (int i = 0; i < _tabs.Length; i++)
            {
                float tx = 4f + i * tw;
                Color tc = (i == _selectedIndex) ? LiquidTheme.NavPillFg : LiquidTheme.TextSecondary;
                DrawTabIcon(g, i, tx + 21f, this.Height / 2f, tc);
                RectangleF r = new RectangleF(tx + 28f, 0, tw - 32f, this.Height);
                TextRenderer.DrawText(g, _tabs[i], this.Font, Rectangle.Round(r), tc,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private static void DrawTabIcon(Graphics g, int tabIndex, float cx, float cy, Color col)
        {
            using (Pen p = new Pen(col, 1.35f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (tabIndex == 0) // Sliders (滤镜)
                {
                    g.DrawLine(p, cx - 5.5f, cy - 3.5f, cx + 5.5f, cy - 3.5f);
                    g.DrawLine(p, cx - 5.5f, cy, cx + 5.5f, cy);
                    g.DrawLine(p, cx - 5.5f, cy + 3.5f, cx + 5.5f, cy + 3.5f);
                    using (SolidBrush b = new SolidBrush(col))
                    {
                        g.FillEllipse(b, cx - 3.2f, cy - 5.2f, 3.4f, 3.4f);
                        g.FillEllipse(b, cx + 0.8f, cy - 1.7f, 3.4f, 3.4f);
                        g.FillEllipse(b, cx - 2.2f, cy + 1.8f, 3.4f, 3.4f);
                    }
                }
                else if (tabIndex == 1) // Link (联动)
                {
                    g.DrawArc(p, cx - 5.2f, cy - 2.6f, 5.4f, 5.2f, 90, 180);
                    g.DrawArc(p, cx - 0.2f, cy - 2.6f, 5.4f, 5.2f, 270, 180);
                    g.DrawLine(p, cx - 2.0f, cy, cx + 2.0f, cy);
                }
                else if (tabIndex == 2) // Gear (设置)
                {
                    g.DrawEllipse(p, cx - 2.4f, cy - 2.4f, 4.8f, 4.8f);
                    for (int a = 0; a < 6; a++)
                    {
                        double rad = a * Math.PI / 3.0;
                        g.DrawLine(p,
                            cx + (float)(Math.Cos(rad) * 3.8), cy + (float)(Math.Sin(rad) * 3.8),
                            cx + (float)(Math.Cos(rad) * 5.6), cy + (float)(Math.Sin(rad) * 5.6));
                    }
                }
                else // Info circle (关于)
                {
                    g.DrawEllipse(p, cx - 5.4f, cy - 5.4f, 10.8f, 10.8f);
                    g.DrawLine(p, cx, cy - 0.6f, cx, cy + 2.8f);
                    using (SolidBrush b = new SolidBrush(col))
                        g.FillEllipse(b, cx - 0.9f, cy - 3.3f, 1.8f, 1.8f);
                }
            }
        }
    }

    /// <summary>
    /// 1:1 Studio About Page Canvas (subtle ambient pastel mint/lavender wave ribbons,
    /// centered pea-pod squircle logo, bold title, version, and floating 2-row Author/QQ card with copy icon).
    /// Zero flicker, single double-buffered pass, Light & Dark theme synchronized.
    /// </summary>
    public class AboutPagePanel : Control
    {
        public Image LogoDark;
        public Image LogoLight;
        public Image AuthorAvatar;
        public string AppName = "毛豆滤镜小助手";
        public string VersionText = "Version 5.0";
        public string AuthorText = "Maodu";
        public string QqText = "554330073";

        public event EventHandler CopyQqClicked;
        public event EventHandler UpdateActionClicked;

        // Update UI state
        public int UpdateState = 0; // 0=Idle, 1=Checking, 2=UpToDate, 3=Available, 4=Downloading, 5=Error
        public string UpdateButtonText = "检查更新";
        public string UpdateSubText = "";
        public int DownloadProgress = 0;

        private bool _hoverQqRow = false;
        private bool _hoverUpdateBtn = false;
        private Rectangle _qqRowRect = Rectangle.Empty;
        private Rectangle _updateBtnRect = Rectangle.Empty;

        public AboutPagePanel()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Dock = DockStyle.Fill;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hitQq = _qqRowRect.Contains(e.Location);
            bool hitUpd = _updateBtnRect.Contains(e.Location) && (UpdateState != 1 && UpdateState != 4);
            if (hitQq != _hoverQqRow || hitUpd != _hoverUpdateBtn)
            {
                _hoverQqRow = hitQq;
                _hoverUpdateBtn = hitUpd;
                this.Cursor = (hitQq || hitUpd) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverQqRow || _hoverUpdateBtn)
            {
                _hoverQqRow = false;
                _hoverUpdateBtn = false;
                this.Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                if (_qqRowRect.Contains(e.Location))
                {
                    if (CopyQqClicked != null) CopyQqClicked(this, EventArgs.Empty);
                }
                else if (_updateBtnRect.Contains(e.Location) && UpdateState != 1 && UpdateState != 4)
                {
                    if (UpdateActionClicked != null) UpdateActionClicked(this, EventArgs.Empty);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int w = this.Width;
            int h = this.Height;
            if (w <= 20 || h <= 20) return;

            Color baseCanvas = LiquidTheme.IsDark ? LiquidTheme.BgCanvas : Color.FromArgb(247, 250, 253);
            g.Clear(baseCanvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            // 1. Background pattern & ambient glows
            if (LiquidTheme.IsDark)
            {
                // Subtle diagonal tiled "MD" brand monogram watermark on Ember pure carbon
                GraphicsState st = g.Save();
                g.TranslateTransform(w / 2f, h / 2f);
                g.RotateTransform(-14f);
                g.TranslateTransform(-w / 2f, -h / 2f);
                using (Font wmFont = new Font("Segoe UI", 34f, FontStyle.Bold | FontStyle.Italic))
                using (SolidBrush wmBrush = new SolidBrush(Color.FromArgb(10, 255, 255, 255)))
                {
                    int stepX = 148;
                    int stepY = 86;
                    for (int row = -2; row <= (h / stepY) + 3; row++)
                    {
                        int xOffset = (row % 2 == 0) ? 0 : stepX / 2;
                        for (int col = -2; col <= (w / stepX) + 3; col++)
                            g.DrawString("MD", wmFont, wmBrush, col * stepX + xOffset, row * stepY);
                    }
                }
                g.Restore(st);

                // Subtle neutral studio rim-glow behind centered hero logo
                using (GraphicsPath centerGlow = new GraphicsPath())
                {
                    centerGlow.AddEllipse(w * 0.22f, -h * 0.04f, w * 0.56f, h * 0.68f);
                    using (PathGradientBrush pgb = new PathGradientBrush(centerGlow))
                    {
                        pgb.CenterColor = Color.FromArgb(24, 255, 255, 255);
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, baseCanvas) };
                        g.FillPath(pgb, centerGlow);
                    }
                }
            }
            else
            {
                using (GraphicsPath leftGlow = new GraphicsPath())
                {
                    leftGlow.AddEllipse(-w * 0.22f, h * 0.14f, w * 0.58f, h * 0.72f);
                    using (PathGradientBrush pgb = new PathGradientBrush(leftGlow))
                    {
                        pgb.CenterColor = Color.FromArgb(42, 130, 240, 195);
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, baseCanvas) };
                        g.FillPath(pgb, leftGlow);
                    }
                }
                using (GraphicsPath rightGlow = new GraphicsPath())
                {
                    rightGlow.AddEllipse(w * 0.62f, h * 0.10f, w * 0.60f, h * 0.76f);
                    using (PathGradientBrush pgb = new PathGradientBrush(rightGlow))
                    {
                        pgb.CenterColor = Color.FromArgb(40, 165, 186, 255);
                        pgb.SurroundColors = new Color[] { Color.FromArgb(0, baseCanvas) };
                        g.FillPath(pgb, rightGlow);
                    }
                }

                using (Pen wl = new Pen(Color.FromArgb(45, 140, 230, 195), 1.5f))
                {
                    g.DrawBezier(wl, -20, h * 0.24f, w * 0.14f, h * 0.42f, w * 0.18f, h * 0.52f, w * 0.34f, h * 0.72f);
                    g.DrawBezier(wl, -20, h * 0.38f, w * 0.12f, h * 0.50f, w * 0.16f, h * 0.62f, w * 0.28f, h * 0.80f);
                }
                using (Pen wr = new Pen(Color.FromArgb(45, 165, 185, 250), 1.5f))
                {
                    g.DrawBezier(wr, w * 0.66f, h * 0.62f, w * 0.78f, h * 0.34f, w * 0.88f, h * 0.24f, w + 20, h * 0.30f);
                    g.DrawBezier(wr, w * 0.72f, h * 0.76f, w * 0.84f, h * 0.50f, w * 0.92f, h * 0.42f, w + 20, h * 0.48f);
                }
            }

            // 2. Centered Pea-Pod Squircle Logo (124x124) with soft ambient shadow
            int iconSize = 124;
            int iconX = (w - iconSize) / 2;
            int iconY = Math.Max(38, (h - 460) / 2);

            using (GraphicsPath sh = LiquidTheme.RoundedRect(iconX + 2, iconY + 10, iconSize - 4, iconSize - 4, 28f))
            using (SolidBrush sb = new SolidBrush(LiquidTheme.IsDark ? Color.FromArgb(65, 0, 0, 0) : Color.FromArgb(22, 15, 23, 42)))
                g.FillPath(sb, sh);

            Image activeLogo = LogoDark ?? LogoLight;
            if (activeLogo != null)
            {
                g.DrawImage(activeLogo, iconX, iconY, iconSize, iconSize);
            }

            // 3. Bold App Title (with refined optical tracking) + Clean Version
            using (Font titleFont = new Font(FontManager.BrandTitle.FontFamily, 20f, FontManager.BrandTitle.Style))
            using (SolidBrush titleBrush = new SolidBrush(LiquidTheme.TextDark))
            using (StringFormat sf = StringFormat.GenericTypographic)
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                float totalW = 0f;
                float[] widths = new float[AppName.Length];
                for (int i = 0; i < AppName.Length; i++)
                {
                    widths[i] = g.MeasureString(AppName[i].ToString(), titleFont, PointF.Empty, sf).Width;
                    totalW += widths[i] + (i < AppName.Length - 1 ? 1.8f : 0f);
                }
                float tx = (w - totalW) / 2f;
                float ty = iconY + iconSize + 26f;
                for (int i = 0; i < AppName.Length; i++)
                {
                    g.DrawString(AppName[i].ToString(), titleFont, titleBrush, tx, ty, sf);
                    tx += widths[i] + 1.8f;
                }
            }

            TextRenderer.DrawText(g, VersionText, FontManager.Body,
                new Rectangle(0, iconY + iconSize + 70, w, 24), LiquidTheme.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // 4. Unified Author Profile Card (Circular Avatar + Maodu + Author Tag + QQ + Copy Button)
            int cardW = 412;
            int cardH = 88;
            int cardX = (w - cardW) / 2;
            int cardY = iconY + iconSize + 114;

            if (!LiquidTheme.IsDark)
            {
                using (GraphicsPath csh = LiquidTheme.RoundedRect(cardX, cardY + 6, cardW, cardH, 18f))
                using (SolidBrush csb = new SolidBrush(Color.FromArgb(14, 15, 23, 42)))
                    g.FillPath(csb, csh);
            }

            _qqRowRect = new Rectangle(cardX, cardY, cardW, cardH);

            using (GraphicsPath cardPath = LiquidTheme.RoundedRect(cardX, cardY, cardW, cardH, 18f))
            {
                Color cardFill = _hoverQqRow ? LiquidTheme.BgSurface : LiquidTheme.BgCard;
                using (SolidBrush cbg = new SolidBrush(cardFill))
                    g.FillPath(cbg, cardPath);

                // Circular Author Avatar on left (54x54)
                int avSize = 54;
                int avX = cardX + 20;
                int avY = cardY + (cardH - avSize) / 2;
                if (AuthorAvatar != null)
                {
                    using (GraphicsPath avCircle = new GraphicsPath())
                    {
                        avCircle.AddEllipse(avX, avY, avSize, avSize);
                        g.SetClip(avCircle);
                        g.DrawImage(AuthorAvatar, avX, avY, avSize, avSize);
                        g.ResetClip();
                    }
                }
                using (Pen avRing = new Pen(LiquidTheme.BorderHairline, 1.5f))
                    g.DrawEllipse(avRing, avX, avY, avSize, avSize);

                // Middle Stack: Author ID + subtle "作者" pill, and "QQ · 554330073" right underneath
                int textX = avX + avSize + 16;
                using (Font nameFont = new Font(FontManager.BrandTitle.FontFamily, 12.0f, FontManager.BrandTitle.Style))
                {
                    TextRenderer.DrawText(g, AuthorText, nameFont,
                        new Rectangle(textX, cardY + 18, 120, 24), LiquidTheme.TextDark,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                    Size nameSz = TextRenderer.MeasureText(AuthorText, nameFont);
                    int tagX = textX + nameSz.Width + 4;
                    int tagY = cardY + 21;
                    using (GraphicsPath tagPath = LiquidTheme.RoundedRect(tagX, tagY, 38, 19, 9.5f))
                    {
                        using (SolidBrush tb = new SolidBrush(LiquidTheme.SecondaryBg))
                            g.FillPath(tb, tagPath);
                        using (Pen tp = new Pen(LiquidTheme.BorderHairline, 1f))
                            g.DrawPath(tp, tagPath);
                    }
                    TextRenderer.DrawText(g, "作者", FontManager.Caption,
                        new Rectangle(tagX, tagY, 38, 19), LiquidTheme.TextSecondary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }

                TextRenderer.DrawText(g, "QQ  ·  " + QqText, FontManager.Body,
                    new Rectangle(textX, cardY + 46, 200, 22), LiquidTheme.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                // Right Copy Pill Icon
                int cpSize = 34;
                int cpX = cardX + cardW - cpSize - 20;
                int cpY = cardY + (cardH - cpSize) / 2;
                using (GraphicsPath cpPath = LiquidTheme.RoundedRect(cpX, cpY, cpSize, cpSize, 10f))
                {
                    using (SolidBrush cpb = new SolidBrush(_hoverQqRow ? LiquidTheme.SecondaryHover : LiquidTheme.SecondaryBg))
                        g.FillPath(cpb, cpPath);
                    using (Pen cpp = new Pen(LiquidTheme.BorderHairline, 1f))
                        g.DrawPath(cpp, cpPath);
                }
                DrawCopyIcon(g, cpX + cpSize / 2f, cpY + cpSize / 2f, _hoverQqRow ? LiquidTheme.TextDark : LiquidTheme.TextSecondary);

                using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                    g.DrawPath(bp, cardPath);
                if (LiquidTheme.IsDark)
                {
                    using (Pen tp = new Pen(LiquidTheme.BorderTopSheen, 1f))
                        g.DrawLine(tp, cardX + 18, cardY + 0.5f, cardX + cardW - 18, cardY + 0.5f);
                }
            }

            // 5. Minimalist GitHub Auto-Update Strip (aligned directly below Author Card)
            int updY = cardY + cardH + 16;
            int updH = 44;
            _updateBtnRect = new Rectangle(cardX, updY, cardW, updH);

            using (GraphicsPath upPath = LiquidTheme.RoundedRect(cardX, updY, cardW, updH, 13f))
            {
                bool isPrimaryStyle = (UpdateState == 3);
                Color upBg = isPrimaryStyle
                    ? (_hoverUpdateBtn ? LiquidTheme.PrimaryHover : LiquidTheme.PrimaryBg)
                    : (_hoverUpdateBtn ? LiquidTheme.SecondaryHover : LiquidTheme.BgCard);
                using (SolidBrush ub = new SolidBrush(upBg))
                    g.FillPath(ub, upPath);

                // Live download progress fill bar inside the pill
                if (UpdateState == 4 && DownloadProgress > 0)
                {
                    int progW = Math.Max(8, (int)(cardW * Math.Min(100, DownloadProgress) / 100.0));
                    g.SetClip(upPath);
                    using (SolidBrush pb = new SolidBrush(Color.FromArgb(46, LiquidTheme.ToggleActive)))
                        g.FillRectangle(pb, cardX, updY, progW, updH);
                    g.ResetClip();
                }

                if (!isPrimaryStyle)
                {
                    using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                        g.DrawPath(bp, upPath);
                }

                Color upFg = isPrimaryStyle ? LiquidTheme.PrimaryFg : LiquidTheme.TextDark;
                string label = string.IsNullOrEmpty(UpdateButtonText) ? "检查更新" : UpdateButtonText;

                if (UpdateState == 2)
                {
                    // Subtle emerald dot for up-to-date status
                    Size sz = TextRenderer.MeasureText(label, FontManager.Button);
                    int dotX = cardX + (cardW - sz.Width) / 2 - 12;
                    using (SolidBrush db = new SolidBrush(LiquidTheme.ToggleActive))
                        g.FillEllipse(db, dotX, updY + (updH - 7) / 2, 7, 7);
                }

                TextRenderer.DrawText(g, label, FontManager.Button,
                    new Rectangle(cardX, updY, cardW, updH), upFg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            if (!string.IsNullOrEmpty(UpdateSubText))
            {
                TextRenderer.DrawText(g, UpdateSubText, FontManager.Caption,
                    new Rectangle(cardX, updY + updH + 8, cardW, 20), LiquidTheme.TextSecondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }

        private static void DrawPersonIcon(Graphics g, float cx, float cy, Color col)
        {
            using (Pen p = new Pen(col, 1.35f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawEllipse(p, cx - 3.0f, cy - 6.0f, 6.0f, 6.0f);
                g.DrawArc(p, cx - 5.8f, cy + 1.4f, 11.6f, 8.0f, 180, 180);
            }
        }

        private static void DrawChatIcon(Graphics g, float cx, float cy, Color col)
        {
            using (Pen p = new Pen(col, 1.35f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawArc(p, cx - 6.0f, cy - 5.2f, 12.0f, 9.6f, 145, 315);
                g.DrawLine(p, cx - 4.4f, cy + 2.8f, cx - 5.6f, cy + 5.6f);
                g.DrawLine(p, cx - 5.6f, cy + 5.6f, cx - 1.8f, cy + 4.2f);
            }
        }

        private static void DrawCopyIcon(Graphics g, float cx, float cy, Color col)
        {
            using (Pen p = new Pen(col, 1.35f))
            {
                p.LineJoin = LineJoin.Round;
                using (GraphicsPath front = LiquidTheme.RoundedRect(cx - 2.6f, cy - 2.4f, 7.6f, 8.4f, 1.8f))
                    g.DrawPath(p, front);
                g.DrawLine(p, cx - 4.8f, cy + 3.4f, cx - 4.8f, cy - 4.6f);
                g.DrawLine(p, cx - 4.8f, cy - 4.6f, cx + 2.4f, cy - 4.6f);
            }
        }
    }

    /// <summary>
    /// Designer-crafted Brand Wordmark ("毛豆滤镜" with custom +1.5px optical tracking + lightweight "5.0" pill badge).
    /// Zero flicker, theme-aware Light/Dark styling.
    /// </summary>
    /// <summary>
    /// Ember / Linear Style Vertical Sidebar Navigation with top-lit metallic graphite active pill
    /// and 240Hz demand-driven spring glide. Zero flicker!
    /// </summary>
    public class EmberSidebarNav : Control
    {
        private string[] _tabs = new string[] { "滤镜", "联动", "设置", "关于" };
        private int _selectedIndex = 0;
        private int _hoverIndex = -1;
        private const int RowH = 40;
        private const int RowGap = 4;
        private Spring1D _pillSpring = new Spring1D(0f, 440f, 34f);

        public event EventHandler SelectedIndexChanged;

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (value >= 0 && value < _tabs.Length)
                {
                    _selectedIndex = value;
                    _pillSpring.Target = _selectedIndex * (RowH + RowGap);
                    LiquidTheme.RequestFrame();
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public EmberSidebarNav()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.Hand;
            this.Font = FontManager.NavTab ?? new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            this.Size = new Size(192, 180);
        }

        public bool StepAnimation(float dt)
        {
            if (_pillSpring.Step(dt)) { if (this.Visible) Invalidate(); return true; }
            return false;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = e.Y / (RowH + RowGap);
            if (idx < 0 || idx >= _tabs.Length || (e.Y % (RowH + RowGap)) > RowH) idx = -1;
            if (idx != _hoverIndex) { _hoverIndex = idx; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hoverIndex = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                int idx = e.Y / (RowH + RowGap);
                if (idx >= 0 && idx < _tabs.Length && idx != _selectedIndex)
                    this.SelectedIndex = idx;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgSidebar);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = this.Width - 1;

            // Hover subtle pill
            if (_hoverIndex >= 0 && _hoverIndex != _selectedIndex)
            {
                int hy = _hoverIndex * (RowH + RowGap);
                using (GraphicsPath hp = LiquidTheme.RoundedRect(0.5f, hy + 0.5f, w - 1f, RowH - 1f, 10f))
                using (SolidBrush hb = new SolidBrush(LiquidTheme.SecondaryBg))
                    g.FillPath(hb, hp);
            }

            // Active Ember top-lit metallic graphite pill
            float py = _pillSpring.Value;
            using (GraphicsPath pill = LiquidTheme.RoundedRect(0.5f, py + 0.5f, w - 1f, RowH - 1f, 10f))
            {
                if (LiquidTheme.IsDark)
                {
                    using (LinearGradientBrush gb = new LinearGradientBrush(
                        new RectangleF(0, py, w, RowH),
                        Color.FromArgb(40, 40, 44), Color.FromArgb(26, 26, 29), 90f))
                        g.FillPath(gb, pill);
                    using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                        g.DrawPath(bp, pill);
                    using (Pen tp = new Pen(LiquidTheme.BorderTopSheen, 1f))
                        g.DrawLine(tp, 10f, py + 0.5f, w - 10f, py + 0.5f);
                }
                else
                {
                    using (SolidBrush pb = new SolidBrush(LiquidTheme.NavPillBg))
                        g.FillPath(pb, pill);
                    using (Pen bp = new Pen(LiquidTheme.NavPillBorder, 1f))
                        g.DrawPath(bp, pill);
                }
            }

            // Row icons & labels
            for (int i = 0; i < _tabs.Length; i++)
            {
                int ry = i * (RowH + RowGap);
                Color tc = (i == _selectedIndex) ? LiquidTheme.NavPillFg : LiquidTheme.TextSecondary;
                DrawSidebarIcon(g, i, 22f, ry + RowH / 2f, tc);
                TextRenderer.DrawText(g, _tabs[i], this.Font,
                    new Rectangle(42, ry, w - 50, RowH), tc,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
        }

        public static void DrawSidebarIcon(Graphics g, int tabIndex, float cx, float cy, Color col)
        {
            using (Pen p = new Pen(col, 1.4f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (tabIndex == 0) // Sliders
                {
                    g.DrawLine(p, cx - 5.5f, cy - 3.6f, cx + 5.5f, cy - 3.6f);
                    g.DrawLine(p, cx - 5.5f, cy, cx + 5.5f, cy);
                    g.DrawLine(p, cx - 5.5f, cy + 3.6f, cx + 5.5f, cy + 3.6f);
                    using (SolidBrush b = new SolidBrush(col))
                    {
                        g.FillEllipse(b, cx - 3.2f, cy - 5.3f, 3.4f, 3.4f);
                        g.FillEllipse(b, cx + 0.8f, cy - 1.7f, 3.4f, 3.4f);
                        g.FillEllipse(b, cx - 2.2f, cy + 1.9f, 3.4f, 3.4f);
                    }
                }
                else if (tabIndex == 1) // Link
                {
                    g.DrawArc(p, cx - 5.2f, cy - 2.6f, 5.4f, 5.2f, 90, 180);
                    g.DrawArc(p, cx - 0.2f, cy - 2.6f, 5.4f, 5.2f, 270, 180);
                    g.DrawLine(p, cx - 2.0f, cy, cx + 2.0f, cy);
                }
                else if (tabIndex == 2) // Gear
                {
                    g.DrawEllipse(p, cx - 2.4f, cy - 2.4f, 4.8f, 4.8f);
                    for (int a = 0; a < 6; a++)
                    {
                        double rad = a * Math.PI / 3.0;
                        g.DrawLine(p,
                            cx + (float)(Math.Cos(rad) * 3.8), cy + (float)(Math.Sin(rad) * 3.8),
                            cx + (float)(Math.Cos(rad) * 5.6), cy + (float)(Math.Sin(rad) * 5.6));
                    }
                }
                else // Info circle
                {
                    g.DrawEllipse(p, cx - 5.4f, cy - 5.4f, 10.8f, 10.8f);
                    g.DrawLine(p, cx, cy - 0.6f, cx, cy + 2.8f);
                    using (SolidBrush b = new SolidBrush(col))
                        g.FillEllipse(b, cx - 0.9f, cy - 3.3f, 1.8f, 1.8f);
                }
            }
        }
    }

    /// <summary>
    /// Ember Top-Bar Breadcrumb Title ([icon] 滤镜 / 联动 / 设置 / 关于) + Bottom Sidebar Status Badge.
    /// </summary>
    public class EmberBreadcrumbTitle : Control
    {
        public new int TabIndex = 0;
        private static readonly string[] Names = new string[] { "滤镜", "联动", "设置", "关于" };

        public EmberBreadcrumbTitle()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Font = FontManager.NavTab ?? new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            this.Size = new Size(160, 32);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCanvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int idx = (TabIndex >= 0 && TabIndex < Names.Length) ? TabIndex : 0;
            EmberSidebarNav.DrawSidebarIcon(g, idx, 10f, this.Height / 2f, LiquidTheme.TextSecondary);
            TextRenderer.DrawText(g, Names[idx], this.Font,
                new Rectangle(26, 0, this.Width - 28, this.Height), LiquidTheme.TextDark,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }

    public class EmberStatusCard : Control
    {
        public string PresetName = "默认还原";
        public bool IsActive = true;

        public EmberStatusCard()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Size = new Size(192, 68);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgSidebar);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = this.Width - 1;
            int h = this.Height - 1;
            using (GraphicsPath p = LiquidTheme.RoundedRect(0.5f, 0.5f, w - 1f, h - 1f, 12f))
            {
                using (SolidBrush bg = new SolidBrush(LiquidTheme.BgCard))
                    g.FillPath(bg, p);
                using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                    g.DrawPath(bp, p);
            }

            Color dotCol = IsActive ? LiquidTheme.ToggleActive : LiquidTheme.TextSecondary;
            using (SolidBrush db = new SolidBrush(dotCol))
                g.FillEllipse(db, 14f, 16f, 7f, 7f);

            TextRenderer.DrawText(g, IsActive ? "滤镜运行中" : "滤镜已暂停", FontManager.Caption,
                new Rectangle(27, 10, w - 34, 18), LiquidTheme.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            TextRenderer.DrawText(g, PresetName, FontManager.Value,
                new Rectangle(14, 34, w - 24, 24), LiquidTheme.TextDark,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// Anti-aliased circular color swatch dot with subtle hover & crisp active selection ring (Zero flicker).
    /// </summary>
    public class FlatColorSwatch : Control
    {
        public Color SwatchColor = Color.White;
        public bool IsSelected = false;
        private bool _hovered = false;

        public FlatColorSwatch()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            this.Cursor = Cursors.Hand;
            this.Size = new Size(26, 26);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float cx = (this.Width - 1f) / 2f;
            float cy = (this.Height - 1f) / 2f;

            if (IsSelected)
            {
                float rr = 11.5f;
                using (Pen rp = new Pen(LiquidTheme.TextDark, 1.6f))
                    g.DrawEllipse(rp, cx - rr, cy - rr, rr * 2f, rr * 2f);
            }

            float r = IsSelected ? 8.2f : (_hovered ? 10.2f : 9.2f);
            using (SolidBrush br = new SolidBrush(SwatchColor))
                g.FillEllipse(br, cx - r, cy - r, r * 2f, r * 2f);
            using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                g.DrawEllipse(bp, cx - r, cy - r, r * 2f, r * 2f);
        }
    }

    public class FlatBrandLockup : Control
    {
        public string BrandText = "毛豆滤镜";
        public string BadgeText = "5.0";

        public FlatBrandLockup()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.BackColor = LiquidTheme.BgCard;
            this.Size = new Size(210, 44);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(this.Parent != null ? this.Parent.BackColor : LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            float x = 2f;
            float cy = this.Height / 2f;

            using (Font wordFont = new Font(FontManager.BrandTitle.FontFamily, 13.0f, FontManager.BrandTitle.Style))
            using (SolidBrush fg = new SolidBrush(LiquidTheme.TextDark))
            using (StringFormat sf = StringFormat.GenericTypographic)
            {
                sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                bool isAscii = true;
                for (int i = 0; i < BrandText.Length; i++) if (BrandText[i] > 127) { isAscii = false; break; }
                float track = isAscii ? 0.35f : 1.6f;
                float textH = g.MeasureString(BrandText, wordFont, PointF.Empty, sf).Height;
                float textY = cy - textH / 2f - 0.5f;

                for (int i = 0; i < BrandText.Length; i++)
                {
                    string ch = BrandText[i].ToString();
                    g.DrawString(ch, wordFont, fg, x, textY, sf);
                    SizeF sz = g.MeasureString(ch, wordFont, PointF.Empty, sf);
                    x += sz.Width + track;
                }
            }

            if (!string.IsNullOrEmpty(BadgeText))
            {
                float bx = x + 7f;
                float bw = 36f;
                float bh = 20f;
                float by = cy - bh / 2f;

                Color badgeBg = LiquidTheme.IsDark ? LiquidTheme.NavPillBg : LiquidTheme.SecondaryBg;
                Color badgeBd = LiquidTheme.IsDark ? LiquidTheme.NavPillBorder : LiquidTheme.BorderHairline;
                Color badgeFg = LiquidTheme.IsDark ? LiquidTheme.NavPillFg : LiquidTheme.TextSecondary;

                using (GraphicsPath bp = LiquidTheme.RoundedRect(bx, by, bw, bh, 10f))
                {
                    using (SolidBrush bg = new SolidBrush(badgeBg))
                        g.FillPath(bg, bp);
                    using (Pen pen = new Pen(badgeBd, 1f))
                        g.DrawPath(pen, bp);
                }

                using (Font badgeFont = new Font(FontManager.Value.FontFamily, 8.0f, FontManager.Value.Style))
                {
                    TextRenderer.DrawText(g, BadgeText, badgeFont,
                        new Rectangle((int)bx, (int)by, (int)bw, (int)bh), badgeFg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
        }
    }

    public class LiquidAvatarBadge : Control
    {
        public Image AvatarImage;

        public LiquidAvatarBadge()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            this.Size = new Size(132, 132);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            int s = Math.Min(this.Width, this.Height) - 6;
            int ox = (this.Width - s) / 2;
            int oy = (this.Height - s) / 2;

            using (Pen rp = new Pen(LiquidTheme.BorderHairline, 2f))
                g.DrawEllipse(rp, ox, oy, s, s);

            int pad = 4;
            using (GraphicsPath circle = new GraphicsPath())
            {
                circle.AddEllipse(ox + pad, oy + pad, s - pad * 2, s - pad * 2);
                g.SetClip(circle);
                if (AvatarImage != null)
                    g.DrawImage(AvatarImage, ox + pad, oy + pad, s - pad * 2, s - pad * 2);
                g.ResetClip();
            }
        }
    }

    /// <summary>
    /// Custom-drawn Minimalist Flat Preset List with sleek 4px floating pill scrollbar (ZERO Win32 scrollbar!).
    /// </summary>
    public class FlatPresetList : Control
    {
        private List<string> _items = new List<string>();
        private int _selectedIndex = -1;
        private int _hoverIndex = -1;
        private int _scrollY = 0;
        private int _itemHeight = 30;
        private bool _draggingThumb = false;
        private bool _hoverScroll = false;
        private int _dragStartY = 0;
        private int _dragStartScroll = 0;

        public event EventHandler SelectedIndexChanged;

        public List<string> Items { get { return _items; } }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int clamped = (value >= 0 && value < _items.Count) ? value : -1;
                if (clamped != _selectedIndex)
                {
                    _selectedIndex = clamped;
                    EnsureVisible(_selectedIndex);
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public void SetSelectedIndexQuiet(int index)
        {
            _selectedIndex = (index >= 0 && index < _items.Count) ? index : -1;
            EnsureVisible(_selectedIndex);
            Invalidate();
        }

        public void RefreshItems()
        {
            ClampScroll();
            Invalidate();
        }

        public FlatPresetList()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.Hand;
            this.Font = FontManager.Body ?? new Font("Microsoft YaHei UI", 9.5f);
            this.BackColor = LiquidTheme.BgCard;
        }

        private int InnerTop { get { return 6; } }
        private int ViewportHeight { get { return Math.Max(1, this.Height - 12); } }
        private int ContentHeight { get { return _items.Count * _itemHeight; } }
        private int MaxScroll { get { return Math.Max(0, ContentHeight - ViewportHeight); } }

        private void ClampScroll()
        {
            if (_scrollY < 0) _scrollY = 0;
            int max = MaxScroll;
            if (_scrollY > max) _scrollY = max;
        }

        public void EnsureVisible(int idx)
        {
            if (idx < 0 || idx >= _items.Count) return;
            int rowTop = idx * _itemHeight;
            int rowBot = rowTop + _itemHeight;
            if (rowTop < _scrollY) _scrollY = rowTop;
            else if (rowBot > _scrollY + ViewportHeight) _scrollY = rowBot - ViewportHeight;
            ClampScroll();
        }

        public int IndexFromPoint(Point pt)
        {
            if (pt.Y < InnerTop || pt.Y > this.Height - 6) return -1;
            int idx = (pt.Y - InnerTop + _scrollY) / _itemHeight;
            return (idx >= 0 && idx < _items.Count) ? idx : -1;
        }

        private RectangleF GetScrollThumbRect()
        {
            int max = MaxScroll;
            if (max <= 0) return RectangleF.Empty;
            float trackTop = 8f;
            float trackH = Math.Max(10f, this.Height - 16f);
            float thumbH = Math.Max(28f, trackH * ((float)ViewportHeight / Math.Max(1, ContentHeight)));
            float ratio = (float)_scrollY / max;
            float thumbY = trackTop + ratio * (trackH - thumbH);
            return new RectangleF(this.Width - 10f, thumbY, 4.5f, thumbH);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (MaxScroll <= 0) return;
            _scrollY -= (e.Delta / 120) * _itemHeight * 2;
            ClampScroll();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingThumb)
            {
                int max = MaxScroll;
                if (max > 0)
                {
                    RectangleF tr = GetScrollThumbRect();
                    float trackH = Math.Max(1f, (this.Height - 16f) - tr.Height);
                    int dy = e.Y - _dragStartY;
                    _scrollY = _dragStartScroll + (int)(dy * (max / trackH));
                    ClampScroll();
                    Invalidate();
                }
                return;
            }

            bool onScroll = (MaxScroll > 0 && e.X >= this.Width - 16);
            int hi = onScroll ? -1 : IndexFromPoint(e.Location);
            if (hi != _hoverIndex || onScroll != _hoverScroll)
            {
                _hoverIndex = hi;
                _hoverScroll = onScroll;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1 || _hoverScroll)
            {
                _hoverIndex = -1;
                _hoverScroll = false;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            this.Focus();
            if (e.Button == MouseButtons.Left)
            {
                if (MaxScroll > 0 && e.X >= this.Width - 16)
                {
                    RectangleF tr = GetScrollThumbRect();
                    if (e.Y >= tr.Top - 4 && e.Y <= tr.Bottom + 4)
                    {
                        _draggingThumb = true;
                        _dragStartY = e.Y;
                        _dragStartScroll = _scrollY;
                        this.Capture = true;
                    }
                    else
                    {
                        float ratio = Math.Max(0f, Math.Min(1f, (e.Y - 8f) / Math.Max(1f, this.Height - 16f)));
                        _scrollY = (int)(ratio * MaxScroll);
                        ClampScroll();
                        Invalidate();
                    }
                    return;
                }

                int idx = IndexFromPoint(e.Location);
                if (idx >= 0) this.SelectedIndex = idx;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingThumb)
            {
                _draggingThumb = false;
                this.Capture = false;
                Invalidate();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = this.Width - 1;
            int h = this.Height - 1;
            if (w <= 4 || h <= 4) return;

            using (GraphicsPath box = LiquidTheme.RoundedRect(0.5f, 0.5f, w - 1f, h - 1f, 12f))
            {
                using (SolidBrush bg = new SolidBrush(LiquidTheme.BgSurface))
                    g.FillPath(bg, box);

                g.SetClip(new Rectangle(2, InnerTop, this.Width - 4, ViewportHeight));

                bool hasScroll = MaxScroll > 0;
                int rightPad = hasScroll ? 15 : 8;

                int first = Math.Max(0, _scrollY / _itemHeight);
                int last = Math.Min(_items.Count - 1, (_scrollY + ViewportHeight) / _itemHeight + 1);
                for (int i = first; i <= last; i++)
                {
                    int y = InnerTop + i * _itemHeight - _scrollY;
                    Rectangle rowRect = new Rectangle(6, y + 2, this.Width - 6 - rightPad, _itemHeight - 4);
                    bool selected = (i == _selectedIndex);
                    bool hovered = (i == _hoverIndex && !selected);

                    if (selected)
                    {
                        using (GraphicsPath pill = LiquidTheme.RoundedRect(rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height, 9f))
                        using (SolidBrush pb = new SolidBrush(LiquidTheme.PrimaryBg))
                            g.FillPath(pb, pill);
                    }
                    else if (hovered)
                    {
                        using (GraphicsPath pill = LiquidTheme.RoundedRect(rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height, 9f))
                        using (SolidBrush hb = new SolidBrush(LiquidTheme.SecondaryHover))
                            g.FillPath(hb, pill);
                    }

                    Color fg = selected ? LiquidTheme.PrimaryFg : LiquidTheme.TextDark;
                    TextRenderer.DrawText(g, _items[i], this.Font,
                        new Rectangle(rowRect.X + 10, rowRect.Y, rowRect.Width - 14, rowRect.Height),
                        fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                }

                g.ResetClip();

                // Sleek 4.5px floating pill scrollbar (no ugly Win32 bar!)
                if (hasScroll)
                {
                    RectangleF tr = GetScrollThumbRect();
                    Color thumbCol = (_draggingThumb || _hoverScroll)
                        ? LiquidTheme.TextSecondary
                        : LiquidTheme.LerpColor(LiquidTheme.BgSurface, LiquidTheme.TextSecondary, 0.45f);
                    using (GraphicsPath tp = LiquidTheme.RoundedRect(tr.X, tr.Y, tr.Width, tr.Height, 2.2f))
                    using (SolidBrush tb = new SolidBrush(thumbCol))
                        g.FillPath(tb, tp);
                }

                using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                    g.DrawPath(bp, box);
            }
        }
    }

    /// <summary>
    /// Zero-Flicker In-Form Minimalist Flat Dropdown.
    /// Renders its menu as a double-buffered child overlay inside the SAME Form (ZERO new Win32 popup HWND = ZERO flash at 60~360Hz!).
    /// </summary>
    public class FlatDropdown : Control, IMessageFilter
    {
        private List<string> _items = new List<string>();
        private int _selectedIndex = -1;
        private bool _hovered = false;
        private bool _open = false;
        private FlatPresetList _overlayList;
        private Form _hostForm;

        public event EventHandler SelectedIndexChanged;

        public List<string> Items { get { return _items; } }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int clamped = (value >= 0 && value < _items.Count) ? value : -1;
                if (clamped != _selectedIndex)
                {
                    _selectedIndex = clamped;
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
            }
        }

        public string SelectedText
        {
            get { return (_selectedIndex >= 0 && _selectedIndex < _items.Count) ? _items[_selectedIndex] : ""; }
        }

        public void SetSelectedIndexQuiet(int idx)
        {
            _selectedIndex = (idx >= 0 && idx < _items.Count) ? idx : -1;
            Invalidate();
        }

        public FlatDropdown()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.Hand;
            this.Font = FontManager.Body ?? new Font("Microsoft YaHei UI", 9.5f);
            this.Size = new Size(220, 32);
            this.BackColor = LiquidTheme.BgCard;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                if (_open) ClosePopup();
                else ShowPopup();
            }
        }

        private void ShowPopup()
        {
            if (_items.Count == 0) return;
            Form form = this.FindForm();
            if (form == null) return;

            _hostForm = form;
            _open = true;
            Invalidate();

            int maxRows = Math.Min(7, _items.Count);
            int popH = maxRows * 30 + 12;

            // Convert this control's location into host Form client coordinates
            Point screenPt = this.PointToScreen(Point.Empty);
            Point formPt = form.PointToClient(screenPt);

            // Auto-flip upward if not enough room below inside the form
            int y = formPt.Y + this.Height + 4;
            if (y + popH > form.ClientSize.Height - 10 && formPt.Y - popH - 4 >= 10)
                y = formPt.Y - popH - 4;

            _overlayList = new FlatPresetList();
            _overlayList.Font = this.Font;
            _overlayList.Location = new Point(formPt.X, y);
            _overlayList.Size = new Size(this.Width, popH);
            foreach (string it in _items) _overlayList.Items.Add(it);
            _overlayList.SetSelectedIndexQuiet(_selectedIndex);
            _overlayList.SelectedIndexChanged += (s, ev) =>
            {
                int picked = _overlayList.SelectedIndex;
                ClosePopup();
                if (picked >= 0) this.SelectedIndex = picked;
            };

            form.Controls.Add(_overlayList);
            _overlayList.BringToFront();
            _overlayList.Focus();

            _hostForm.Deactivate += HostForm_Deactivate;
            Application.AddMessageFilter(this);
        }

        private void HostForm_Deactivate(object sender, EventArgs e)
        {
            ClosePopup();
        }

        public void ClosePopup()
        {
            if (!_open) return;
            _open = false;
            Application.RemoveMessageFilter(this);
            if (_hostForm != null)
            {
                _hostForm.Deactivate -= HostForm_Deactivate;
                if (_overlayList != null)
                {
                    _hostForm.Controls.Remove(_overlayList);
                    _overlayList.Dispose();
                    _overlayList = null;
                }
                _hostForm = null;
            }
            if (!this.IsDisposed) Invalidate();
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (!_open) return false;
            const int WM_LBUTTONDOWN = 0x0201;
            const int WM_RBUTTONDOWN = 0x0204;
            const int WM_KEYDOWN = 0x0100;

            if (m.Msg == WM_KEYDOWN && (Keys)m.WParam.ToInt32() == Keys.Escape)
            {
                ClosePopup();
                return true;
            }

            if (m.Msg == WM_LBUTTONDOWN || m.Msg == WM_RBUTTONDOWN)
            {
                Point cursor = Cursor.Position;
                bool inSelf = this.RectangleToScreen(this.ClientRectangle).Contains(cursor);
                bool inList = (_overlayList != null && !_overlayList.IsDisposed &&
                    _overlayList.RectangleToScreen(_overlayList.ClientRectangle).Contains(cursor));
                if (!inSelf && !inList)
                    ClosePopup();
            }
            return false;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!this.Visible && _open) ClosePopup();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClosePopup();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = this.Width - 1;
            int h = this.Height - 1;
            if (w <= 4 || h <= 4) return;

            Color bgCol = _hovered || _open ? LiquidTheme.SecondaryHover : LiquidTheme.BgSurface;
            Color bdCol = _open ? LiquidTheme.TextSecondary : LiquidTheme.BorderHairline;

            using (GraphicsPath pill = LiquidTheme.RoundedRect(0.5f, 0.5f, w - 1f, h - 1f, 10f))
            {
                using (SolidBrush bg = new SolidBrush(bgCol))
                    g.FillPath(bg, pill);
                using (Pen bp = new Pen(bdCol, 1f))
                    g.DrawPath(bp, pill);
            }

            string text = SelectedText;
            if (string.IsNullOrEmpty(text)) text = "请选择";
            Color fg = string.IsNullOrEmpty(SelectedText) ? LiquidTheme.TextSecondary : LiquidTheme.TextDark;
            TextRenderer.DrawText(g, text, this.Font,
                new Rectangle(12, 0, this.Width - 36, this.Height),
                fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            // Crisp anti-aliased vector chevron (flips cleanly when open)
            float cx = this.Width - 16f;
            float cy = this.Height / 2f;
            using (Pen cp = new Pen(LiquidTheme.TextSecondary, 1.65f))
            {
                cp.StartCap = LineCap.Round;
                cp.EndCap = LineCap.Round;
                cp.LineJoin = LineJoin.Round;
                if (_open)
                {
                    g.DrawLines(cp, new PointF[] {
                        new PointF(cx - 4.2f, cy + 2.0f),
                        new PointF(cx, cy - 2.2f),
                        new PointF(cx + 4.2f, cy + 2.0f)
                    });
                }
                else
                {
                    g.DrawLines(cp, new PointF[] {
                        new PointF(cx - 4.2f, cy - 2.0f),
                        new PointF(cx, cy + 2.2f),
                        new PointF(cx + 4.2f, cy - 2.0f)
                    });
                }
            }
        }
    }

    /// <summary>
    /// Theme-aware minimalist flat renderer for ContextMenuStrip (tray, preset right-click, share menu).
    /// </summary>
    public class FlatMenuRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush bg = new SolidBrush(LiquidTheme.BgCard))
                e.Graphics.FillRectangle(bg, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                e.Graphics.DrawRectangle(bp, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle r = new Rectangle(4, 2, e.Item.Width - 8, e.Item.Height - 4);
            if (e.Item.Selected)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = LiquidTheme.RoundedRect(r.X, r.Y, r.Width, r.Height, 6f))
                using (SolidBrush b = new SolidBrush(LiquidTheme.SecondaryHover))
                    e.Graphics.FillPath(b, p);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = LiquidTheme.TextDark;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(LiquidTheme.BorderHairline, 1f))
                e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // Keep uniform flat card surface without white left strip
        }
    }
}
