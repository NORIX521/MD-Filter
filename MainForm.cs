using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GameFilterStudio
{
    public class CurvePreviewPanel : Panel
    {
        public FilterParams Params;
        public bool FilterEnabled;
        private Bitmap _swatchBmp;

        public CurvePreviewPanel()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer, true);
            this.BackColor = LiquidTheme.BgCard;
            _swatchBmp = new Bitmap(64, 1);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = this.Width;
            int h = this.Height;
            int swatchH = 12;
            int chartW = w - 2;
            int chartH = h - swatchH - 12;
            if (chartW <= 10 || chartH <= 10) return;

            Rectangle chartRect = new Rectangle(1, 1, chartW, chartH);

            using (GraphicsPath bgPath = LiquidTheme.RoundedRect(chartRect.X, chartRect.Y, chartRect.Width, chartRect.Height, 12f))
            {
                using (SolidBrush bg = new SolidBrush(LiquidTheme.BgSurface))
                    g.FillPath(bg, bgPath);

                g.SetClip(bgPath);
                using (Pen gridPen = new Pen(LiquidTheme.BorderHairline, 1f))
                {
                    for (int i = 1; i < 4; i++)
                    {
                        int gx = chartRect.Left + chartW * i / 4;
                        int gy = chartRect.Top + chartH * i / 4;
                        g.DrawLine(gridPen, gx, chartRect.Top, gx, chartRect.Bottom);
                        g.DrawLine(gridPen, chartRect.Left, gy, chartRect.Right, gy);
                    }
                }

                using (Pen diagPen = new Pen(LiquidTheme.TextSecondary, 1f))
                {
                    diagPen.DashStyle = DashStyle.Dash;
                    g.DrawLine(diagPen, chartRect.Left, chartRect.Bottom, chartRect.Right, chartRect.Top);
                }

                FilterParams active = (FilterEnabled && Params != null) ? Params : new FilterParams();
                PointF[] pts = new PointF[64];
                for (int i = 0; i < 64; i++)
                {
                    double x = i / 63.0;
                    double y = FilterEngine.EvaluateToneCurve(x, active);
                    float px = chartRect.Left + (float)(x * chartW);
                    float py = chartRect.Bottom - (float)(y * chartH);
                    pts[i] = new PointF(px, py);
                }

                if (FilterEnabled)
                {
                    using (Pen curvePen = new Pen(LiquidTheme.TrackActive, 2.2f))
                        g.DrawLines(curvePen, pts);
                }
                else
                {
                    using (Pen curvePen = new Pen(LiquidTheme.TextSecondary, 1.8f))
                        g.DrawLines(curvePen, pts);
                }

                g.ResetClip();
                using (Pen border = new Pen(LiquidTheme.BorderHairline, 1f))
                    g.DrawPath(border, bgPath);
            }

            int swatchY = chartRect.Bottom + 10;
            FilterParams act = (FilterEnabled && Params != null) ? Params : new FilterParams();
            float[,] mat = FilterEngine.BuildColorMatrix(act);
            for (int i = 0; i < 64; i++)
            {
                double t = i / 63.0;
                Color baseCol = HsvToRgb(t * 360.0, 0.85, 0.90);
                double r = FilterEngine.EvaluateToneCurve(baseCol.R / 255.0, act);
                double gr = FilterEngine.EvaluateToneCurve(baseCol.G / 255.0, act);
                double b = FilterEngine.EvaluateToneCurve(baseCol.B / 255.0, act);
                double nr = r * mat[0, 0] + gr * mat[1, 0] + b * mat[2, 0] + mat[4, 0];
                double ng = r * mat[0, 1] + gr * mat[1, 1] + b * mat[2, 1] + mat[4, 1];
                double nb = r * mat[0, 2] + gr * mat[1, 2] + b * mat[2, 2] + mat[4, 2];
                _swatchBmp.SetPixel(i, 0, Color.FromArgb(ClampByte(nr), ClampByte(ng), ClampByte(nb)));
            }

            using (GraphicsPath sp = LiquidTheme.RoundedRect(1, swatchY, chartW, swatchH, 6f))
            {
                g.SetClip(sp);
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_swatchBmp, new Rectangle(1, swatchY, chartW, swatchH));
                g.ResetClip();
                using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                    g.DrawPath(bp, sp);
            }
        }

        private static int ClampByte(double v)
        {
            int iv = (int)Math.Round(v * 255.0);
            return iv < 0 ? 0 : (iv > 255 ? 255 : iv);
        }

        private static Color HsvToRgb(double h, double s, double v)
        {
            double c = v * s;
            double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
            double m = v - c;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromArgb(ClampByte(r + m), ClampByte(g + m), ClampByte(b + m));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _swatchBmp != null) { _swatchBmp.Dispose(); _swatchBmp = null; }
            base.Dispose(disposing);
        }
    }

    public class MainForm : Form
    {
        private const int WM_SETREDRAW = 0x000B;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_HOTKEY = 0x0312;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HT_CAPTION = 0x0002;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_NOREPEAT = 0x4000;

        private const int HK_TOGGLE = 1001;
        private const int HK_RESET = 1002;
        private const int HK_CROSSHAIR = 1003;
        private const int HK_TOGGLE_F5 = 1004;
        private const int HK_PRESET_1 = 1011;
        private const int HK_PRESET_2 = 1012;
        private const int HK_PRESET_3 = 1013;
        private const int HK_PRESET_4 = 1014;

        private const string STARTUP_REG_KEY = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string STARTUP_APP_NAME = "GameFilterStudio";

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
        [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const uint RDW_INVALIDATE = 0x0001;
        private const uint RDW_ALLCHILDREN = 0x0080;
        private const uint RDW_UPDATENOW = 0x0100;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;

        private FilterEngine _engine;
        private readonly Timer _colorTimer = new Timer { Interval = 1500 };
        private int _restoreTicks;
        private FilterParams _current;
        private AppSettings _settings;
        private List<FilterParams> _presets;
        private List<GameBinding> _bindings;
        private string _presetFilePath;
        private string _bindingFilePath;
        private Image _avatarImg;
        private Image _logoDarkImg;
        private Image _logoLightImg;
        private Image _logoCutoutImg;
        private PictureBox _picLogo;

        private bool _updatingUi = false;
        private bool _realExit = false;
        private int _currentTabIndex = 0;
        private bool _isComparing = false;
        private int _activeRgbChannel = 0; // 0=R, 1=G, 2=B
        private bool _autoSwitchedActive = false;
        private string _lastWatchedProcess = "";
        private string _activeAutoGame = "";
        private bool _startMinimized = false;

        // Overlays & Timers
        private OsdToastForm _osdToast;
        private CrosshairOverlayForm _crosshairForm;
        private Timer _gameWatchTimer;
        private Timer _autoSaveTimer;
        private bool _customPresetDirty = false;
        private AdaptiveVSyncDriver _vsyncDriver;
        private AboutPagePanel _aboutCanvas;
        private ReleaseUpdateInfo _pendingUpdate;
        private bool _previewDirty = false;
        private NotifyIcon _trayIcon;

        // Ember Sidebar & Top Bar Architecture
        private Panel _sidebarPanel;
        private Panel _topBar;
        private Panel _sepVert;
        private Panel _sepSideHeader;
        private Panel _sepTopHeader;
        private EmberSidebarNav _sidebarNav;
        private EmberBreadcrumbTitle _breadcrumb;
        private EmberStatusCard _statusCard;
        private FlatBrandLockup _sideBrand;
        private LiquidButton _btnCompare;
        private WindowControlButton _btnMin;
        private WindowControlButton _btnMax;
        private WindowControlButton _btnClose;
        private List<FlatCardPanel> _flatCards = new List<FlatCardPanel>();
        private List<LiquidButton> _liquidButtons = new List<LiquidButton>();
        private List<LiquidToggleSwitch> _liquidToggles = new List<LiquidToggleSwitch>();
        private List<WindowControlButton> _winButtons = new List<WindowControlButton>();

        // Theme Selector Buttons
        private LiquidButton _btnThemeAuto;
        private LiquidButton _btnThemeLight;
        private LiquidButton _btnThemeDark;

        // Pages
        private Panel _pageFilter;
        private Panel _pageGames;
        private Panel _pageTools;
        private Panel _pageAbout;

        // Header & Host
        private Panel _contentHost;
        private LiquidToggleSwitch _swMasterFilter;

        // Page 1: Filter (Showcase + Fine-Tune Dual View)
        private FlatCardPanel _filterLeftCard;
        private FlatCardPanel _cardSpec;
        private FlatCardPanel _cardPreview;
        private FlatCardPanel _cardBottom;
        private FlatCardPanel _cardBasic;
        private FlatCardPanel _cardTone;
        private FlatCardPanel _cardColor;
        private Label _lblCpuVal;
        private Label _lblGpuTag;
        private Label _lblGpuVal;
        private Label _lblHkTitle;
        private Label _lblHkHint;
        private Label _lblTuneTip;
        private LiquidButton _btnSavePreset;
        private LiquidButton _btnDelPreset;
        private LiquidButton _btnSharePreset;
        private FlatPresetList _presetList;
        private LiquidToggleSwitch _swQuickFilter;
        private Panel _hkKeycapBox;
        private Panel _panelShowcase;
        private Panel _panelTune;
        private LiquidButton _btnModeShowcase;
        private LiquidButton _btnModeTune;
        private LiquidButton _btnCaptureScreen;
        private FilterPreviewPanel _filterPreview;
        private LiquidButton[] _sceneButtons;
        private Label _lblPresetDesc;
        private CurvePreviewPanel _curvePanel;
        private FlatDropdown _cmbStyle;
        private DarkSlider _rgbSlider;
        private Label _lblRgbVal;
        private LiquidButton _btnChR;
        private LiquidButton _btnChG;
        private LiquidButton _btnChB;

        // Page 2: Games
        private FlatCardPanel _gamesCard;
        private LiquidButton _btnDelBind;
        private LiquidButton _btnDefaultBinds;
        private LiquidToggleSwitch _swAutoSwitch;
        private LiquidToggleSwitch _swAutoRestore;
        private LiquidToggleSwitch _swKeepRunning;
        private FlatDropdown _cmbProcess;
        private FlatDropdown _cmbBindPreset;
        private ListView _lvBindings;
        private Label _lblWatchStatus;

        // Page 3: Settings & Crosshair
        private FlatCardPanel _cardCross;
        private FlatCardPanel _cardSys;
        private LiquidToggleSwitch _swCrosshair;
        private FlatDropdown _cmbCrossStyle;
        private DarkSlider _tbCrossSize;
        private DarkSlider _tbCrossThick;
        private DarkSlider _tbCrossGap;
        private DarkSlider _tbCrossOpacity;
        private Label _lblCrossSizeVal;
        private Label _lblCrossThickVal;
        private Label _lblCrossGapVal;
        private Label _lblCrossOpacityVal;
        private FlatColorSwatch _pnlCrossColorPreview;
        private List<FlatColorSwatch> _crossColorSwatches = new List<FlatColorSwatch>();
        private LiquidToggleSwitch _swOsdToast;
        private LiquidToggleSwitch _swAutoStart;
        private LiquidToggleSwitch _swAutoStartSilent;

        private class SliderBinding
        {
            public DarkSlider Bar;
            public Label ValLabel;
            public double Min;
            public double Max;
            public double DefaultVal;
            public bool IsDvc;
            public bool IsGamma;
            public Func<FilterParams, double> Getter;
            public Action<FilterParams, double> Setter;
            public Func<double, string> Formatter;
        }

        private List<SliderBinding> _sliders = new List<SliderBinding>();

        public MainForm(bool startMinimized)
        {
            FontManager.Initialize();
            _startMinimized = startMinimized;
            _avatarImg = LoadEmbeddedResourceImage("GameFilterStudio.avatar.png");
            _logoDarkImg = LoadEmbeddedResourceImage("GameFilterStudio.logo_dark.png");
            _logoLightImg = LoadEmbeddedResourceImage("GameFilterStudio.logo_light.png");
            _logoCutoutImg = LoadEmbeddedResourceImage("GameFilterStudio.logo_cutout.png");
            _engine = new FilterEngine();
            _engine.AdvancedColor = FilterEngine.AdvancedColorEnabled();
            _settings = AppSettings.Load();
            LiquidTheme.Apply(ResolveEffectiveDarkMode());

            string dataDir = AppSettings.GetAppDataDir();
            _presetFilePath = Path.Combine(dataDir, "custom_presets.ini");
            _bindingFilePath = Path.Combine(dataDir, "game_bindings.ini");

            _presets = new List<FilterParams>();
            _presets.AddRange(PresetManager.GetBuiltInPresets());
            _presets.AddRange(PresetManager.LoadCustomPresets(_presetFilePath));
            _bindings = PresetManager.LoadGameBindings(_bindingFilePath);

            SyncAutoStartPathIfEnabled();

            _current = FindPresetByName(_settings.LastPresetName);
            if (_current == null) _current = _presets[0].Clone(_presets[0].Name, true);
            else _current = _current.Clone(_current.Name, _current.IsBuiltIn);

            _osdToast = new OsdToastForm();
            _crosshairForm = new CrosshairOverlayForm(_settings);

            InitializeUi();
            InitializeTray();
            LoadPresetList();
            RefreshBindingPresetDropdown();
            RefreshBindingsListView();
            RefreshRunningProcesses();
            SyncControlsFromParams();
            SyncSettingsControls();
            SwitchTabImmediate(0);
            ApplyLiveFilter(true, true);
            _crosshairForm.RefreshOverlay(_settings);

            _gameWatchTimer = new Timer();
            _gameWatchTimer.Interval = 2000;
            _gameWatchTimer.Tick += GameWatchTimer_Tick;
            _gameWatchTimer.Start();

            // Debounced auto-save for custom presets (zero lag while dragging, guaranteed saved after 400ms!)
            _autoSaveTimer = new Timer();
            _autoSaveTimer.Interval = 400;
            _autoSaveTimer.Tick += (s, e) =>
            {
                _autoSaveTimer.Stop();
                FlushCustomPresetAutoSave();
            };

            // Demand-driven Adaptive Monitor-Native VSync Driver (runs at 60~360Hz ONLY while animating, 0 wakeups when idle!)
            _vsyncDriver = new AdaptiveVSyncDriver(this, OnVSyncFrame);
            LiquidTheme.WakeVSync = () =>
            {
                if (_vsyncDriver != null && this.Visible && this.WindowState != FormWindowState.Minimized)
                    _vsyncDriver.Start();
            };
            UpdateAboutRefreshLabel();

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            _colorTimer.Tick += delegate {
                if (_engine == null) return;
                bool advanced = FilterEngine.AdvancedColorEnabled();
                if (advanced != _engine.AdvancedColor)
                {
                    _engine.AdvancedColor = advanced;
                    _restoreTicks = 2;
                }
                if (_restoreTicks > 0)
                {
                    --_restoreTicks;
                    if (_settings.FilterEnabled) ApplyLiveFilter(true, true);
                }
                UpdateStatusText();
            };
            _colorTimer.Start();
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            this.LocationChanged += (s, e) => RefreshMonitorHz();
        }

        private static bool IsWindowsDarkMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val != null) return Convert.ToInt32(val) == 0;
                    }
                }
            }
            catch { }
            return false;
        }

        private bool ResolveEffectiveDarkMode()
        {
            if (_settings == null) return IsWindowsDarkMode();
            if (_settings.ThemeMode == AppThemeMode.Dark) return true;
            if (_settings.ThemeMode == AppThemeMode.Light) return false;
            return IsWindowsDarkMode();
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (_settings != null && _settings.ThemeMode == AppThemeMode.FollowSystem && this.IsHandleCreated && !this.IsDisposed)
            {
                this.BeginInvoke(new Action(() =>
                {
                    bool wantDark = IsWindowsDarkMode();
                    if (wantDark != LiquidTheme.IsDark)
                        ApplyThemeToTree();
                }));
            }
        }

        private void SetThemeMode(AppThemeMode mode)
        {
            if (_settings.ThemeMode == mode) return;
            _settings.ThemeMode = mode;
            _settings.Save();
            ApplyThemeToTree();
        }

        private void UpdateThemeButtons()
        {
            if (_btnThemeAuto == null) return;
            _btnThemeAuto.IsPrimary = (_settings.ThemeMode == AppThemeMode.FollowSystem);
            _btnThemeLight.IsPrimary = (_settings.ThemeMode == AppThemeMode.Light);
            _btnThemeDark.IsPrimary = (_settings.ThemeMode == AppThemeMode.Dark);
        }

        private void ApplyThemeToTree()
        {
            bool dark = ResolveEffectiveDarkMode();
            LiquidTheme.Apply(dark);
            UpdateThemeButtons();

            if (this.IsHandleCreated && !this.IsDisposed)
            {
                try
                {
                    int useDark = dark ? 1 : 0;
                    DwmSetWindowAttribute(this.Handle, 20, ref useDark, sizeof(int));
                }
                catch { }
                SendMessage(this.Handle, WM_SETREDRAW, 0, 0);
            }

            try
            {
                this.BackColor = LiquidTheme.BgCanvas;
                this.ForeColor = LiquidTheme.TextDark;
                if (_sidebarPanel != null) _sidebarPanel.BackColor = LiquidTheme.BgSidebar;
                if (_topBar != null) _topBar.BackColor = LiquidTheme.BgCanvas;
                if (_sepVert != null) _sepVert.BackColor = LiquidTheme.BorderHairline;
                if (_sepSideHeader != null) _sepSideHeader.BackColor = LiquidTheme.BorderHairline;
                if (_sepTopHeader != null) _sepTopHeader.BackColor = LiquidTheme.BorderHairline;
                if (_contentHost != null) _contentHost.BackColor = LiquidTheme.BgCanvas;
                if (_pageFilter != null) _pageFilter.BackColor = LiquidTheme.BgCanvas;
                if (_panelShowcase != null) _panelShowcase.BackColor = LiquidTheme.BgCanvas;
                if (_panelTune != null) _panelTune.BackColor = LiquidTheme.BgCanvas;
                if (_hkKeycapBox != null) _hkKeycapBox.BackColor = LiquidTheme.BgSurface;
                if (_pageGames != null) _pageGames.BackColor = LiquidTheme.BgCanvas;
                if (_pageTools != null) _pageTools.BackColor = LiquidTheme.BgCanvas;
                if (_pageAbout != null) _pageAbout.BackColor = LiquidTheme.BgCanvas;

                ApplyThemeRecursive(this);
                if (_picLogo != null)
                {
                    _picLogo.BackColor = LiquidTheme.BgSidebar;
                    _picLogo.Image = _logoCutoutImg ?? _logoDarkImg;
                }
                if (_sideBrand != null) _sideBrand.BackColor = LiquidTheme.BgSidebar;
            }
            finally
            {
                if (this.IsHandleCreated && !this.IsDisposed)
                {
                    SendMessage(this.Handle, WM_SETREDRAW, 1, 0);
                    RedrawWindow(this.Handle, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_UPDATENOW);
                }
            }
        }

        private void ApplyThemeRecursive(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is FlatCardPanel)
                {
                    c.BackColor = LiquidTheme.BgCard;
                    c.ForeColor = LiquidTheme.TextDark;
                }
                else if (c is Label)
                {
                    string tag = c.Tag as string;
                    if (tag == "sidebar_secondary")
                    {
                        c.BackColor = LiquidTheme.BgSidebar;
                        c.ForeColor = LiquidTheme.TextSecondary;
                    }
                    else if (tag == "keycap")
                    {
                        c.BackColor = LiquidTheme.BgSurface;
                        c.ForeColor = LiquidTheme.TextDark;
                    }
                    else
                    {
                        c.BackColor = LiquidTheme.BgCard;
                        if (tag == "secondary") c.ForeColor = LiquidTheme.TextSecondary;
                        else if (tag == "accent") c.ForeColor = LiquidTheme.AccentMuted;
                        else c.ForeColor = LiquidTheme.TextDark;
                    }
                }
                else if (c is PictureBox)
                {
                    c.BackColor = LiquidTheme.BgCard;
                }
                else if (c is ListView)
                {
                    c.BackColor = LiquidTheme.BgSurface;
                    c.ForeColor = LiquidTheme.TextDark;
                }
                else if (c is CurvePreviewPanel || c is DarkSlider || c is FlatPresetList || c is FlatDropdown || c is FilterPreviewPanel)
                {
                    c.BackColor = LiquidTheme.BgCard;
                }

                if (c.HasChildren)
                    ApplyThemeRecursive(c);
            }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (this.IsHandleCreated && !this.IsDisposed)
                this.BeginInvoke(new Action(delegate { RefreshMonitorHz(); _restoreTicks = 2; }));
        }

        private void RefreshMonitorHz()
        {
            if (_vsyncDriver == null) return;
            _vsyncDriver.UpdateDetectedRefreshRate();
            UpdateAboutRefreshLabel();
        }

        private static string GetAppVersionString()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            return (v != null) ? ("Version " + v.Major + "." + v.Minor) : "Version 5.4";
        }

        private void UpdateAboutRefreshLabel()
        {
            if (_aboutCanvas != null)
                _aboutCanvas.VersionText = GetAppVersionString();
        }

        public static Image LoadEmbeddedAvatar()
        {
            return LoadEmbeddedResourceImage("GameFilterStudio.avatar.png");
        }

        public static Image LoadEmbeddedResourceImage(string resName)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream st = asm.GetManifestResourceStream(resName))
                {
                    if (st != null)
                    {
                        using (Image tmp = Image.FromStream(st))
                            return new Bitmap(tmp);
                    }
                }
            }
            catch { }
            return null;
        }

        private void OnVSyncFrame(float dt)
        {
            if (!this.Visible || this.WindowState == FormWindowState.Minimized)
            {
                if (_vsyncDriver != null) _vsyncDriver.Pause();
                return;
            }

            bool anyActive = false;

            // Real-time curve & live split-screen preview synced at native monitor Hz
            if (_previewDirty && _pageFilter.Visible)
            {
                _previewDirty = false;
                if (_curvePanel != null && !_curvePanel.IsDisposed)
                {
                    _curvePanel.Params = _current;
                    _curvePanel.FilterEnabled = _settings.FilterEnabled;
                    _curvePanel.Invalidate();
                }
                if (_filterPreview != null && !_filterPreview.IsDisposed)
                {
                    _filterPreview.UpdateFilteredPreview(_current, _settings.FilterEnabled, _current != null ? _current.Name : "默认还原");
                }
            }

            // Smooth native-Hz spring micro-interactions; auto-pause immediately once settled (0 idle UI contention!)
            if (_sidebarNav != null && _sidebarNav.StepAnimation(dt)) anyActive = true;
            if (_filterPreview != null && _filterPreview.StepAnimation(dt)) anyActive = true;
            foreach (LiquidButton btn in _liquidButtons) if (btn.StepAnimation(dt)) anyActive = true;
            foreach (LiquidToggleSwitch sw in _liquidToggles) if (sw.StepAnimation(dt)) anyActive = true;
            foreach (WindowControlButton wb in _winButtons) if (wb.StepAnimation(dt)) anyActive = true;

            if (!anyActive && !_previewDirty && _vsyncDriver != null)
                _vsyncDriver.Pause();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(LiquidTheme.BgCanvas);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_startMinimized)
            {
                this.WindowState = FormWindowState.Minimized;
            }
            else
            {
                LiquidTheme.RequestFrame();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Enable native Windows 11 rounded corners + dark/light border sync
            try
            {
                int pref = 2;
                DwmSetWindowAttribute(this.Handle, 33, ref pref, sizeof(int));
                int useDark = LiquidTheme.IsDark ? 1 : 0;
                DwmSetWindowAttribute(this.Handle, 20, ref useDark, sizeof(int));
            }
            catch { }
            RegisterGlobalHotkeys();
        }

        private void RegisterGlobalHotkeys()
        {
            uint mods = MOD_CONTROL | MOD_ALT | MOD_NOREPEAT;
            RegisterHotKey(this.Handle, HK_TOGGLE, mods, (uint)Keys.F);
            RegisterHotKey(this.Handle, HK_TOGGLE_F5, MOD_CONTROL | MOD_NOREPEAT, (uint)Keys.F5);
            RegisterHotKey(this.Handle, HK_RESET, mods, (uint)Keys.R);
            RegisterHotKey(this.Handle, HK_CROSSHAIR, mods, (uint)Keys.X);
            RegisterHotKey(this.Handle, HK_PRESET_1, mods, (uint)Keys.D1);
            RegisterHotKey(this.Handle, HK_PRESET_2, mods, (uint)Keys.D2);
            RegisterHotKey(this.Handle, HK_PRESET_3, mods, (uint)Keys.D3);
            RegisterHotKey(this.Handle, HK_PRESET_4, mods, (uint)Keys.D4);
        }

        private void UnregisterGlobalHotkeys()
        {
            try
            {
                UnregisterHotKey(this.Handle, HK_TOGGLE);
                UnregisterHotKey(this.Handle, HK_TOGGLE_F5);
                UnregisterHotKey(this.Handle, HK_RESET);
                UnregisterHotKey(this.Handle, HK_CROSSHAIR);
                UnregisterHotKey(this.Handle, HK_PRESET_1);
                UnregisterHotKey(this.Handle, HK_PRESET_2);
                UnregisterHotKey(this.Handle, HK_PRESET_3);
                UnregisterHotKey(this.Handle, HK_PRESET_4);
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST && this.WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                int lp = m.LParam.ToInt32();
                int sx = (short)(lp & 0xFFFF);
                int sy = (short)((lp >> 16) & 0xFFFF);
                Point pt = this.PointToClient(new Point(sx, sy));
                const int grip = 8;
                bool left = pt.X <= grip;
                bool right = pt.X >= this.ClientSize.Width - grip;
                bool top = pt.Y <= grip;
                bool bottom = pt.Y >= this.ClientSize.Height - grip;

                if (top && left) { m.Result = (IntPtr)HTTOPLEFT; return; }
                if (top && right) { m.Result = (IntPtr)HTTOPRIGHT; return; }
                if (bottom && left) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
                if (bottom && right) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
                if (left) { m.Result = (IntPtr)HTLEFT; return; }
                if (right) { m.Result = (IntPtr)HTRIGHT; return; }
                if (top) { m.Result = (IntPtr)HTTOP; return; }
                if (bottom) { m.Result = (IntPtr)HTBOTTOM; return; }
                return;
            }

            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HK_TOGGLE || id == HK_TOGGLE_F5)
                {
                    ToggleFilterEnabled(true);
                }
                else if (id == HK_RESET)
                {
                    ResetToDefault(true);
                }
                else if (id == HK_CROSSHAIR)
                {
                    ToggleCrosshair(true);
                }
                else if (id >= HK_PRESET_1 && id <= HK_PRESET_4)
                {
                    int idx = id - HK_PRESET_1 + 1;
                    if (idx < _presets.Count)
                    {
                        _autoSwitchedActive = false;
                        _activeAutoGame = "";
                        _current = _presets[idx].Clone(_presets[idx].Name, _presets[idx].IsBuiltIn);
                        _settings.LastPresetName = _current.Name;
                        _settings.FilterEnabled = true;
                        _settings.Save();
                        SelectPresetInListQuiet(_current.Name);
                        SyncControlsFromParams();
                        ApplyLiveFilter(true, true);
                        ShowToast("已切换 · " + _presets[idx].Name, LiquidTheme.SkyBlue);
                    }
                }
            }
            base.WndProc(ref m);
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (e.Clicks == 2)
                {
                    ToggleMaximize();
                    return;
                }
                ReleaseCapture();
                SendMessage(this.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
            }
        }

        private void ToggleMaximize()
        {
            if (this.WindowState == FormWindowState.Maximized)
            {
                this.WindowState = FormWindowState.Normal;
            }
            else
            {
                this.MaximizedBounds = Screen.FromControl(this).WorkingArea;
                this.WindowState = FormWindowState.Maximized;
            }
            if (_btnMax != null)
            {
                _btnMax.IsMaximized = (this.WindowState == FormWindowState.Maximized);
                _btnMax.Invalidate();
            }
        }

        private void ShowToast(string msg, Color accent)
        {
            if (_settings != null && _settings.ShowOsdToast && _osdToast != null && !_osdToast.IsDisposed)
                _osdToast.ShowMessage(msg, accent);
        }

        private void GameWatchTimer_Tick(object sender, EventArgs e)
        {
            if (!_settings.AutoGameSwitch || _isComparing) return;

            string activeProc = ForegroundProcessHelper.GetActiveProcessName();
            if (!string.IsNullOrEmpty(activeProc)
                && !string.Equals(activeProc, "MD Filter", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(activeProc, "毛豆滤镜小助手", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(activeProc, "MD Game Filter Studio", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(activeProc, "GameFilterStudio", StringComparison.OrdinalIgnoreCase))
            {
                if (_lblWatchStatus != null && this.Visible)
                    _lblWatchStatus.Text = "当前窗口 · " + activeProc;
            }

            // Dual-screen friendly mode: keep bound game filter active as long as the game process is running
            if (_settings.KeepActiveWhileGameRunning)
            {
                GameBinding running = ForegroundProcessHelper.FindRunningBoundGame(_bindings);
                if (running != null)
                {
                    if (!_autoSwitchedActive || !string.Equals(_activeAutoGame, running.ProcessName, StringComparison.OrdinalIgnoreCase))
                    {
                        ActivateBoundGame(running);
                    }
                    return;
                }
                else if (_autoSwitchedActive && _settings.AutoRestoreOnDesktop)
                {
                    DeactivateBoundGame();
                }
                return;
            }

            if (string.IsNullOrEmpty(activeProc)) return;
            if (string.Equals(activeProc, "MD Filter", StringComparison.OrdinalIgnoreCase)
                || string.Equals(activeProc, "毛豆滤镜小助手", StringComparison.OrdinalIgnoreCase)
                || string.Equals(activeProc, "MD Game Filter Studio", StringComparison.OrdinalIgnoreCase)
                || string.Equals(activeProc, "GameFilterStudio", StringComparison.OrdinalIgnoreCase)) return;
            if (string.Equals(activeProc, _lastWatchedProcess, StringComparison.OrdinalIgnoreCase)) return;

            _lastWatchedProcess = activeProc;
            GameBinding matched = null;
            foreach (GameBinding b in _bindings)
            {
                if (b.Enabled && string.Equals(b.ProcessName, activeProc, StringComparison.OrdinalIgnoreCase))
                {
                    matched = b;
                    break;
                }
            }

            if (matched != null) ActivateBoundGame(matched);
            else if (_autoSwitchedActive && _settings.AutoRestoreOnDesktop) DeactivateBoundGame();
        }

        private void ActivateBoundGame(GameBinding matched)
        {
            FilterParams target = FindPresetByName(matched.PresetName);
            if (target == null) return;
            _autoSwitchedActive = true;
            _activeAutoGame = matched.ProcessName;
            _current = target.Clone(target.Name, target.IsBuiltIn);
            _settings.FilterEnabled = true;
            _updatingUi = true;
            _swMasterFilter.SetCheckedQuiet(true);
            _updatingUi = false;
            SelectPresetInListQuiet(target.Name);
            SyncControlsFromParams();
            ApplyLiveFilter(true, true);
            ShowToast(matched.ProcessName + " · " + target.Name, LiquidTheme.SkyBlue);
        }

        private void DeactivateBoundGame()
        {
            _autoSwitchedActive = false;
            _activeAutoGame = "";
            _engine.Reset();
            _previewDirty = true;
            UpdateStatusText();
            ShowToast("已还原默认色彩", LiquidTheme.BlushPink);
        }

        private void InitializeUi()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);

            this.Text = "MD Filter";
            this.FormBorderStyle = FormBorderStyle.None;
            this.MinimumSize = new Size(980, 660);
            this.Size = new Size(1080, 720);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = LiquidTheme.BgCanvas;
            this.ForeColor = LiquidTheme.TextDark;
            this.Font = FontManager.Body;
            this.MouseDown += DragWindow;

            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream st = asm.GetManifestResourceStream("GameFilterStudio.app.ico"))
                {
                    if (st != null) this.Icon = new Icon(st);
                    else
                    {
                        Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                        if (exeIcon != null) this.Icon = exeIcon;
                    }
                }
            }
            catch { }

            // 1. Ember Left Sidebar (216 x 720)
            _sidebarPanel = new Panel();
            _sidebarPanel.Location = new Point(0, 0);
            _sidebarPanel.Size = new Size(216, 720);
            _sidebarPanel.BackColor = LiquidTheme.BgSidebar;
            _sidebarPanel.MouseDown += DragWindow;
            this.Controls.Add(_sidebarPanel);

            // Sidebar Top Brand Lockup (transparent background-cutout & zoomed pea-pod logo!)
            _picLogo = new PictureBox();
            _picLogo.Size = new Size(36, 36);
            _picLogo.Location = new Point(16, 13);
            _picLogo.BackColor = LiquidTheme.BgSidebar;
            _picLogo.SizeMode = PictureBoxSizeMode.Zoom;
            _picLogo.Image = _logoCutoutImg ?? _logoDarkImg;
            _picLogo.Cursor = Cursors.Hand;
            _picLogo.Click += (s, e) => { _sidebarNav.SelectedIndex = 3; };
            _sidebarPanel.Controls.Add(_picLogo);

            _sideBrand = new FlatBrandLockup();
            _sideBrand.BrandText = "MD Filter";
            _sideBrand.BadgeText = "";
            _sideBrand.BackColor = LiquidTheme.BgSidebar;
            _sideBrand.Location = new Point(60, 10);
            _sideBrand.Size = new Size(140, 42);
            _sideBrand.MouseDown += DragWindow;
            _sidebarPanel.Controls.Add(_sideBrand);

            _sepSideHeader = new Panel();
            _sepSideHeader.Location = new Point(0, 62);
            _sepSideHeader.Size = new Size(216, 1);
            _sepSideHeader.BackColor = LiquidTheme.BorderHairline;
            _sidebarPanel.Controls.Add(_sepSideHeader);

            SmoothLabel lblNavCap = new SmoothLabel();
            lblNavCap.Text = "导航";
            lblNavCap.Font = FontManager.Caption;
            lblNavCap.ForeColor = LiquidTheme.TextSecondary;
            lblNavCap.BackColor = LiquidTheme.BgSidebar;
            lblNavCap.Tag = "sidebar_secondary";
            lblNavCap.Location = new Point(20, 82);
            lblNavCap.AutoSize = true;
            _sidebarPanel.Controls.Add(lblNavCap);

            _sidebarNav = new EmberSidebarNav();
            _sidebarNav.Location = new Point(12, 106);
            _sidebarNav.Size = new Size(192, 180);
            _sidebarNav.SelectedIndexChanged += (s, e) => SwitchTab(_sidebarNav.SelectedIndex);
            _sidebarPanel.Controls.Add(_sidebarNav);

            _statusCard = new EmberStatusCard();
            _statusCard.Location = new Point(12, 636);
            _statusCard.Size = new Size(192, 68);
            _sidebarPanel.Controls.Add(_statusCard);

            // Vertical 1px architectural divider
            _sepVert = new Panel();
            _sepVert.Location = new Point(216, 0);
            _sepVert.Size = new Size(1, 720);
            _sepVert.BackColor = LiquidTheme.BorderHairline;
            this.Controls.Add(_sepVert);

            // 2. Ember Right Top Bar (863 x 62, Draggable)
            _topBar = new Panel();
            _topBar.Location = new Point(217, 0);
            _topBar.Size = new Size(863, 62);
            _topBar.BackColor = LiquidTheme.BgCanvas;
            _topBar.MouseDown += DragWindow;
            this.Controls.Add(_topBar);

            _breadcrumb = new EmberBreadcrumbTitle();
            _breadcrumb.Location = new Point(22, 15);
            _breadcrumb.Size = new Size(160, 32);
            _breadcrumb.MouseDown += DragWindow;
            _topBar.Controls.Add(_breadcrumb);

            _btnCompare = CreateLiquidButton("对比", 74, 32, false);
            _btnCompare.IconKind = 1;
            _btnCompare.CornerRadius = 10f;
            _btnCompare.Location = new Point(588, 15);
            _btnCompare.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    _isComparing = true;
                    _engine.Reset();
                }
            };
            _btnCompare.MouseUp += (s, e) => EndCompare();
            _btnCompare.MouseLeave += (s, e) => { if (_isComparing) EndCompare(); };
            _topBar.Controls.Add(_btnCompare);

            _swMasterFilter = CreateToggle(true);
            _swMasterFilter.Location = new Point(674, 18);
            _swMasterFilter.CheckedChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _settings.FilterEnabled = _swMasterFilter.Checked;
                if (_swQuickFilter != null) _swQuickFilter.SetCheckedQuiet(_settings.FilterEnabled);
                _settings.Save();
                ApplyLiveFilter(true, true);
                ShowToast(_settings.FilterEnabled ? "滤镜已开启 · " + _current.Name : "滤镜已暂停",
                    _settings.FilterEnabled ? LiquidTheme.ToggleActive : LiquidTheme.TextSecondary);
            };
            _topBar.Controls.Add(_swMasterFilter);

            _btnMin = new WindowControlButton(0);
            _btnMin.Location = new Point(740, 15);
            _btnMin.Click += (s, e) => { this.WindowState = FormWindowState.Minimized; };
            _winButtons.Add(_btnMin);
            _topBar.Controls.Add(_btnMin);

            _btnMax = new WindowControlButton(1);
            _btnMax.Location = new Point(778, 15);
            _btnMax.Click += (s, e) => ToggleMaximize();
            _winButtons.Add(_btnMax);
            _topBar.Controls.Add(_btnMax);

            _btnClose = new WindowControlButton(2);
            _btnClose.Location = new Point(816, 15);
            _btnClose.Click += (s, e) => { this.Close(); };
            _winButtons.Add(_btnClose);
            _topBar.Controls.Add(_btnClose);

            _sepTopHeader = new Panel();
            _sepTopHeader.Location = new Point(217, 62);
            _sepTopHeader.Size = new Size(863, 1);
            _sepTopHeader.BackColor = LiquidTheme.BorderHairline;
            this.Controls.Add(_sepTopHeader);

            // 3. Right Content Host (863 x 657, Opaque BgCanvas = ZERO flash!)
            _contentHost = new Panel();
            _contentHost.Location = new Point(217, 63);
            _contentHost.Size = new Size(863, 657);
            _contentHost.BackColor = LiquidTheme.BgCanvas;
            this.Controls.Add(_contentHost);

            _pageFilter = BuildFilterPage();
            _pageGames = BuildGamesPage();
            _pageTools = BuildToolsPage();
            _pageAbout = BuildAboutPage();

            _contentHost.Controls.Add(_pageFilter);
            _contentHost.Controls.Add(_pageGames);
            _contentHost.Controls.Add(_pageTools);
            _contentHost.Controls.Add(_pageAbout);
        }

        private void EndCompare()
        {
            if (!_isComparing) return;
            _isComparing = false;
            ApplyLiveFilter(true, true);
        }

        private static Bitmap MakeCircleImage(Image src, int size)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddEllipse(1, 1, size - 2, size - 2);
                    g.SetClip(p);
                    g.DrawImage(src, 1, 1, size - 2, size - 2);
                    g.ResetClip();
                    using (Pen rp = new Pen(Color.White, 2f))
                        g.DrawEllipse(rp, 1, 1, size - 2, size - 2);
                }
            }
            return bmp;
        }

        private FlatCardPanel CreateFlatCard(int x, int y, int w, int h, float radius)
        {
            FlatCardPanel c = new FlatCardPanel();
            c.CornerRadius = radius;
            c.Location = new Point(x, y);
            c.Size = new Size(w, h);
            _flatCards.Add(c);
            return c;
        }

        private LiquidButton CreateLiquidButton(string text, int w, int h, bool primary)
        {
            LiquidButton btn = new LiquidButton();
            btn.Text = text;
            btn.Size = new Size(w, h);
            btn.IsPrimary = primary;
            _liquidButtons.Add(btn);
            return btn;
        }

        private LiquidToggleSwitch CreateToggle(bool initial)
        {
            LiquidToggleSwitch sw = new LiquidToggleSwitch();
            sw.SetCheckedQuiet(initial);
            _liquidToggles.Add(sw);
            return sw;
        }

        private void SwitchTabImmediate(int index)
        {
            _currentTabIndex = index;
            if (_breadcrumb != null) { _breadcrumb.TabIndex = index; _breadcrumb.Invalidate(); }
            _pageFilter.Visible = (index == 0);
            _pageGames.Visible = (index == 1);
            _pageTools.Visible = (index == 2);
            _pageAbout.Visible = (index == 3);
            if (index == 1) RefreshRunningProcesses();
        }

        private void SwitchTab(int index)
        {
            if (index == _currentTabIndex) return;
            if (index == 1) RefreshRunningProcesses();

            if (!this.Visible || !_contentHost.IsHandleCreated)
            {
                SwitchTabImmediate(index);
                return;
            }

            // Instant, atomic opaque switch inside WM_SETREDRAW lock = ZERO flash frame, ZERO text flicker!
            SendMessage(_contentHost.Handle, WM_SETREDRAW, 0, 0);
            try
            {
                SwitchTabImmediate(index);
                if (index == 0) { _previewDirty = true; LiquidTheme.RequestFrame(); }
            }
            finally
            {
                SendMessage(_contentHost.Handle, WM_SETREDRAW, 1, 0);
            }
            RedrawWindow(_contentHost.Handle, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_UPDATENOW);
        }

        private void SwitchFilterSubView(bool showShowcase)
        {
            if (_panelShowcase == null || _panelTune == null) return;
            if (_btnModeShowcase != null) { _btnModeShowcase.IsPrimary = showShowcase; _btnModeShowcase.Invalidate(); }
            if (_btnModeTune != null) { _btnModeTune.IsPrimary = !showShowcase; _btnModeTune.Invalidate(); }
            if (_btnCaptureScreen != null) _btnCaptureScreen.Visible = showShowcase;

            if (_pageFilter.IsHandleCreated)
            {
                SendMessage(_pageFilter.Handle, WM_SETREDRAW, 0, 0);
                try
                {
                    _panelShowcase.Visible = showShowcase;
                    _panelTune.Visible = !showShowcase;
                }
                finally
                {
                    SendMessage(_pageFilter.Handle, WM_SETREDRAW, 1, 0);
                }
                RedrawWindow(_pageFilter.Handle, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_UPDATENOW);
            }
            else
            {
                _panelShowcase.Visible = showShowcase;
                _panelTune.Visible = !showShowcase;
            }
            _previewDirty = true;
            LiquidTheme.RequestFrame();
        }

        private void SelectPreviewScene(int idx)
        {
            if (_filterPreview == null) return;
            _filterPreview.LoadBuiltInScene(idx);
            if (_sceneButtons != null)
            {
                for (int i = 0; i < _sceneButtons.Length; i++)
                {
                    _sceneButtons[i].IsPrimary = (i == idx);
                    _sceneButtons[i].Invalidate();
                }
            }
            _previewDirty = true;
            LiquidTheme.RequestFrame();
        }

        private void CaptureLiveScreenToPreview()
        {
            try
            {
                this.Hide();
                Application.DoEvents();
                System.Threading.Thread.Sleep(180);

                Rectangle bounds = Screen.FromControl(this).Bounds;
                using (Bitmap full = new Bitmap(bounds.Width, bounds.Height))
                {
                    using (Graphics g = Graphics.FromImage(full))
                        g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                    _filterPreview.SetCustomCapture(full);
                }

                if (_sceneButtons != null)
                {
                    for (int i = 0; i < _sceneButtons.Length; i++)
                    {
                        _sceneButtons[i].IsPrimary = false;
                        _sceneButtons[i].Invalidate();
                    }
                }
            }
            catch { }
            finally
            {
                this.Show();
                this.Activate();
                _previewDirty = true;
                LiquidTheme.RequestFrame();
            }
        }

        private Panel BuildFilterPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = LiquidTheme.BgCanvas;

            // Left Flat Card: Filter Status + Preset List + Shortcut Keycap (Reference Functional Layout in Ember Style)
            _filterLeftCard = CreateFlatCard(20, 20, 248, 617, 14f);
            FlatCardPanel leftCard = _filterLeftCard;
            page.Controls.Add(leftCard);

            leftCard.Controls.Add(CreateLabel("滤镜状态", 18, 20, LiquidTheme.TextDark));
            _swQuickFilter = CreateToggle(true);
            _swQuickFilter.Location = new Point(184, 17);
            _swQuickFilter.CheckedChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _settings.FilterEnabled = _swQuickFilter.Checked;
                if (_swMasterFilter != null) _swMasterFilter.SetCheckedQuiet(_settings.FilterEnabled);
                _settings.Save();
                ApplyLiveFilter(true, true);
                ShowToast(_settings.FilterEnabled ? "滤镜已开启 · " + _current.Name : "滤镜已暂停",
                    _settings.FilterEnabled ? LiquidTheme.ToggleActive : LiquidTheme.TextSecondary);
            };
            leftCard.Controls.Add(_swQuickFilter);

            leftCard.Controls.Add(CreateSectionTitle("滤镜方案", 18, 58));

            _presetList = new FlatPresetList();
            _presetList.Location = new Point(16, 90);
            _presetList.Size = new Size(216, 368);
            _presetList.SelectedIndexChanged += PresetList_SelectedIndexChanged;
            _presetList.MouseUp += PresetList_MouseUp;
            leftCard.Controls.Add(_presetList);

            _btnSavePreset = CreateLiquidButton("新建", 66, 30, true);
            _btnSavePreset.CornerRadius = 9f;
            _btnSavePreset.Location = new Point(16, 470);
            _btnSavePreset.Click += BtnSavePreset_Click;
            leftCard.Controls.Add(_btnSavePreset);

            _btnDelPreset = CreateLiquidButton("删除", 66, 30, false);
            _btnDelPreset.CornerRadius = 9f;
            _btnDelPreset.Location = new Point(91, 470);
            _btnDelPreset.Click += BtnDelPreset_Click;
            leftCard.Controls.Add(_btnDelPreset);

            _btnSharePreset = CreateLiquidButton("分享", 66, 30, false);
            _btnSharePreset.CornerRadius = 9f;
            _btnSharePreset.Location = new Point(166, 470);
            _btnSharePreset.Click += BtnExportMenu_Click;
            leftCard.Controls.Add(_btnSharePreset);

            _lblHkTitle = CreateLabel("滤镜快捷键", 18, 518, LiquidTheme.TextDark);
            leftCard.Controls.Add(_lblHkTitle);
            _lblHkHint = CreateLabel("开启 / 关闭滤镜", 18, 540, LiquidTheme.TextSecondary, "secondary");
            _lblHkHint.Font = FontManager.Caption;
            leftCard.Controls.Add(_lblHkHint);

            _hkKeycapBox = new Panel();
            _hkKeycapBox.Location = new Point(16, 566);
            _hkKeycapBox.Size = new Size(216, 34);
            _hkKeycapBox.BackColor = LiquidTheme.BgSurface;
            leftCard.Controls.Add(_hkKeycapBox);

            SmoothLabel lblKeycap = new SmoothLabel();
            lblKeycap.Text = "Ctrl + F5";
            lblKeycap.Font = FontManager.Value;
            lblKeycap.ForeColor = LiquidTheme.TextDark;
            lblKeycap.BackColor = LiquidTheme.BgSurface;
            lblKeycap.Tag = "keycap";
            lblKeycap.Dock = DockStyle.Fill;
            lblKeycap.TextAlign = ContentAlignment.MiddleCenter;
            _hkKeycapBox.Controls.Add(lblKeycap);

            // Right Side Top Mode Switcher: "效果演示" (Default) | "精细调参" + "截取当前屏幕"
            _btnModeShowcase = CreateLiquidButton("效果演示", 92, 32, true);
            _btnModeShowcase.CornerRadius = 10f;
            _btnModeShowcase.Location = new Point(284, 20);
            _btnModeShowcase.Click += (s, e) => SwitchFilterSubView(true);
            page.Controls.Add(_btnModeShowcase);

            _btnModeTune = CreateLiquidButton("精细调参", 92, 32, false);
            _btnModeTune.CornerRadius = 10f;
            _btnModeTune.Location = new Point(386, 20);
            _btnModeTune.Click += (s, e) => SwitchFilterSubView(false);
            page.Controls.Add(_btnModeTune);

            _btnCaptureScreen = CreateLiquidButton("截取当前屏幕", 114, 32, false);
            _btnCaptureScreen.CornerRadius = 10f;
            _btnCaptureScreen.Location = new Point(729, 20);
            _btnCaptureScreen.Click += (s, e) => CaptureLiveScreenToPreview();
            page.Controls.Add(_btnCaptureScreen);

            // --- Sub-View 1: Showcase (Hardware Spec + Real-Time Split Preview + Scene Switcher + Curve) ---
            _panelShowcase = new Panel();
            _panelShowcase.Location = new Point(284, 62);
            _panelShowcase.Size = new Size(559, 575);
            _panelShowcase.BackColor = LiquidTheme.BgCanvas;
            page.Controls.Add(_panelShowcase);

            // Real Local CPU & GPU Spec Strip
            _cardSpec = CreateFlatCard(0, 0, 559, 44, 12f);
            FlatCardPanel cardSpec = _cardSpec;
            _panelShowcase.Controls.Add(cardSpec);

            string cpuText = HardwareSpecHelper.GetCpuName();
            string gpuText = HardwareSpecHelper.GetGpuName();
            Label lblCpuTag = CreateLabel("处理器", 16, 13, LiquidTheme.TextSecondary, "secondary");
            lblCpuTag.Font = FontManager.Caption;
            cardSpec.Controls.Add(lblCpuTag);
            SmoothLabel lblCpuVal = new SmoothLabel();
            lblCpuVal.Text = cpuText;
            lblCpuVal.Font = FontManager.Caption;
            lblCpuVal.ForeColor = LiquidTheme.TextDark;
            lblCpuVal.BackColor = LiquidTheme.BgCard;
            lblCpuVal.AutoEllipsis = true;
            lblCpuVal.Location = new Point(62, 13);
            lblCpuVal.Size = new Size(202, 18);
            cardSpec.Controls.Add(lblCpuVal);
            _lblCpuVal = lblCpuVal;

            _lblGpuTag = CreateLabel("显卡", 274, 13, LiquidTheme.TextSecondary, "secondary");
            _lblGpuTag.Font = FontManager.Caption;
            cardSpec.Controls.Add(_lblGpuTag);
            SmoothLabel lblGpuVal = new SmoothLabel();
            lblGpuVal.Text = gpuText;
            lblGpuVal.Font = FontManager.Caption;
            lblGpuVal.ForeColor = LiquidTheme.TextDark;
            lblGpuVal.BackColor = LiquidTheme.BgCard;
            lblGpuVal.AutoEllipsis = true;
            lblGpuVal.Location = new Point(308, 13);
            lblGpuVal.Size = new Size(236, 18);
            cardSpec.Controls.Add(lblGpuVal);
            _lblGpuVal = lblGpuVal;

            // Interactive Before/After Real-Time Split Preview Card
            _cardPreview = CreateFlatCard(0, 56, 559, 356, 14f);
            FlatCardPanel cardPreview = _cardPreview;
            _panelShowcase.Controls.Add(cardPreview);

            _filterPreview = new FilterPreviewPanel();
            _filterPreview.Location = new Point(12, 12);
            _filterPreview.Size = new Size(535, 332);
            cardPreview.Controls.Add(_filterPreview);

            // Bottom Scene Switcher & Live Tone Curve Card
            _cardBottom = CreateFlatCard(0, 424, 559, 151, 14f);
            FlatCardPanel cardBottom = _cardBottom;
            _panelShowcase.Controls.Add(cardBottom);

            cardBottom.Controls.Add(CreateLabel("演示场景", 18, 16, LiquidTheme.TextDark));
            string[] sceneNames = new string[] { "实机画面", "赛博夜景", "森林光影", "室内暗角" };
            _sceneButtons = new LiquidButton[sceneNames.Length];
            for (int i = 0; i < sceneNames.Length; i++)
            {
                int idx = i;
                LiquidButton sb = CreateLiquidButton(sceneNames[i], 70, 28, i == 0);
                sb.CornerRadius = 9f;
                sb.Location = new Point(18 + i * 76, 46);
                sb.Click += (s, e) => SelectPreviewScene(idx);
                _sceneButtons[i] = sb;
                cardBottom.Controls.Add(sb);
            }

            _lblPresetDesc = new SmoothLabel();
            _lblPresetDesc.Text = "显示器原生色彩，不做任何干预";
            _lblPresetDesc.Font = FontManager.Caption;
            _lblPresetDesc.ForeColor = LiquidTheme.TextSecondary;
            _lblPresetDesc.BackColor = LiquidTheme.BgCard;
            _lblPresetDesc.Tag = "secondary";
            _lblPresetDesc.Location = new Point(18, 92);
            _lblPresetDesc.Size = new Size(298, 42);
            cardBottom.Controls.Add(_lblPresetDesc);

            _curvePanel = new CurvePreviewPanel();
            _curvePanel.Location = new Point(332, 14);
            _curvePanel.Size = new Size(211, 123);
            cardBottom.Controls.Add(_curvePanel);

            // --- Sub-View 2: Fine-Tune (All 3 Full Parameter Cards: 基础 / 光影 / 色彩) ---
            _panelTune = new Panel();
            _panelTune.Location = new Point(284, 62);
            _panelTune.Size = new Size(559, 575);
            _panelTune.BackColor = LiquidTheme.BgCanvas;
            _panelTune.Visible = false;
            page.Controls.Add(_panelTune);

            _cardBasic = CreateFlatCard(0, 0, 559, 178, 14f);
            FlatCardPanel cardBasic = _cardBasic;
            _panelTune.Controls.Add(cardBasic);
            cardBasic.Controls.Add(CreateSectionTitle("基础", 22, 14));

            int y = 44;
            y = AddSliderRow(cardBasic, y, "亮度", -0.50, 0.50, 0.0, false, true,
                p => p.Brightness, (p, v) => p.Brightness = v, v => (v >= 0 ? "+" : "") + (v * 100).ToString("F0") + "%");
            y = AddSliderRow(cardBasic, y, "对比度", 0.50, 1.80, 1.0, false, true,
                p => p.Contrast, (p, v) => p.Contrast = v, v => (v * 100).ToString("F0") + "%");
            y = AddSliderRow(cardBasic, y, "鲜艳度", 0.00, 2.20, 1.0, true, false,
                p => p.Saturation, (p, v) => p.Saturation = v,
                v => _engine.IsHardwareVibranceReady ? ((v * 100).ToString("F0") + "%") : "需独显直连");
            AddSliderRow(cardBasic, y, "伽马", 0.50, 2.20, 1.0, false, true,
                p => p.Gamma, (p, v) => p.Gamma = v, v => v.ToString("F2"));

            _cardTone = CreateFlatCard(0, 190, 559, 184, 14f);
            FlatCardPanel cardTone = _cardTone;
            _panelTune.Controls.Add(cardTone);
            cardTone.Controls.Add(CreateSectionTitle("光影", 22, 14));

            y = 44;
            y = AddSliderRow(cardTone, y, "阴影", -0.50, 1.00, 0.0, false, true,
                p => p.ShadowLift, (p, v) => p.ShadowLift = v, v => (v >= 0 ? "+" : "") + (v * 100).ToString("F0") + "%");
            y = AddSliderRow(cardTone, y, "高光", -0.50, 0.90, 0.0, false, true,
                p => p.HighlightRoll, (p, v) => p.HighlightRoll = v, v => (v >= 0 ? "+" : "") + (v * 100).ToString("F0") + "%");
            y = AddSliderRow(cardTone, y, "通透度", 0.00, 1.00, 0.0, false, true,
                p => p.SCurve, (p, v) => p.SCurve = v, v => (v * 100).ToString("F0") + "%");
            AddSliderRow(cardTone, y, "黑点", 0.00, 0.25, 0.0, false, true,
                p => p.BlackLevel, (p, v) => p.BlackLevel = v, v => ((int)Math.Round(v * 255)).ToString());

            _cardColor = CreateFlatCard(0, 386, 559, 189, 14f);
            FlatCardPanel cardColor = _cardColor;
            _panelTune.Controls.Add(cardColor);
            cardColor.Controls.Add(CreateSectionTitle("色彩", 22, 14));

            y = 44;
            y = AddSliderRow(cardColor, y, "色温", -1.00, 1.00, 0.0, false, true,
                p => p.Temperature, (p, v) => p.Temperature = v, v => (v >= 0 ? "+" : "") + (v * 100).ToString("F0"));
            y = AddSliderRow(cardColor, y, "色调", -1.00, 1.00, 0.0, false, true,
                p => p.Tint, (p, v) => p.Tint = v, v => (v >= 0 ? "+" : "") + (v * 100).ToString("F0"));

            // Independent R / G / B Channel Switcher + Shared Smooth Slider
            _btnChR = CreateLiquidButton("R", 26, 24, true);
            _btnChR.CornerRadius = 7f;
            _btnChR.Location = new Point(22, y + 3);
            _btnChR.Click += (s, e) => SelectRgbChannel(0);
            cardColor.Controls.Add(_btnChR);

            _btnChG = CreateLiquidButton("G", 26, 24, false);
            _btnChG.CornerRadius = 7f;
            _btnChG.Location = new Point(52, y + 3);
            _btnChG.Click += (s, e) => SelectRgbChannel(1);
            cardColor.Controls.Add(_btnChG);

            _btnChB = CreateLiquidButton("B", 26, 24, false);
            _btnChB.CornerRadius = 7f;
            _btnChB.Location = new Point(82, y + 3);
            _btnChB.Click += (s, e) => SelectRgbChannel(2);
            cardColor.Controls.Add(_btnChB);

            _rgbSlider = new DarkSlider();
            _rgbSlider.Minimum = 0.50;
            _rgbSlider.Maximum = 1.50;
            _rgbSlider.DefaultValue = 1.00;
            _rgbSlider.Value = 1.00;
            _rgbSlider.Location = new Point(116, y + 2);
            _rgbSlider.Size = new Size(358, 26);
            _rgbSlider.ValueChanged += (s, e) =>
            {
                if (_updatingUi) return;
                if (_activeRgbChannel == 0) _current.RedGain = _rgbSlider.Value;
                else if (_activeRgbChannel == 1) _current.GreenGain = _rgbSlider.Value;
                else _current.BlueGain = _rgbSlider.Value;
                UpdateRgbValueLabel();
                ApplyLiveFilter(false, true);
                ScheduleCustomPresetAutoSave();
            };
            cardColor.Controls.Add(_rgbSlider);

            _lblRgbVal = new SmoothLabel();
            _lblRgbVal.ForeColor = LiquidTheme.TextDark;
            _lblRgbVal.BackColor = LiquidTheme.BgCard;
            _lblRgbVal.Font = FontManager.Value;
            _lblRgbVal.TextAlign = ContentAlignment.MiddleRight;
            _lblRgbVal.Location = new Point(478, y + 4);
            _lblRgbVal.Size = new Size(60, 22);
            cardColor.Controls.Add(_lblRgbVal);
            y += 34;

            cardColor.Controls.Add(CreateLabel("风格", 22, y + 6, LiquidTheme.TextDark));
            _cmbStyle = new FlatDropdown();
            _cmbStyle.Location = new Point(116, y + 1);
            _cmbStyle.Size = new Size(196, 32);
            _cmbStyle.Items.Add("标准");
            _cmbStyle.Items.Add("电影");
            _cmbStyle.Items.Add("夜视");
            _cmbStyle.Items.Add("护眼");
            _cmbStyle.SetSelectedIndexQuiet(0);
            _cmbStyle.SelectedIndexChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _current.Style = (FilterStyleMode)_cmbStyle.SelectedIndex;
                ApplyLiveFilter(false, true);
                ScheduleCustomPresetAutoSave();
            };
            cardColor.Controls.Add(_cmbStyle);

            _lblTuneTip = CreateLabel("双击滑块即可重置", 422, y + 7, LiquidTheme.TextSecondary, "secondary");
            _lblTuneTip.Font = FontManager.Caption;
            cardColor.Controls.Add(_lblTuneTip);

            return page;
        }

        private Panel BuildGamesPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = LiquidTheme.BgCanvas;

            _gamesCard = CreateFlatCard(20, 20, 823, 617, 14f);
            FlatCardPanel card = _gamesCard;
            page.Controls.Add(card);

            card.Controls.Add(CreateSectionTitle("自动联动", 24, 20));
            card.Controls.Add(CreateLabel("切入游戏自动开启对应滤镜，回到桌面自动还原。", 24, 50, LiquidTheme.TextSecondary, "secondary"));

            _swAutoSwitch = CreateToggle(true);
            _swAutoSwitch.Location = new Point(24, 86);
            _swAutoSwitch.CheckedChanged += (s, e) => { if (!_updatingUi) { _settings.AutoGameSwitch = _swAutoSwitch.Checked; _settings.Save(); } };
            card.Controls.Add(_swAutoSwitch);
            card.Controls.Add(CreateLabel("自动切换", 80, 90, LiquidTheme.TextDark));

            _swAutoRestore = CreateToggle(true);
            _swAutoRestore.Location = new Point(176, 86);
            _swAutoRestore.CheckedChanged += (s, e) => { if (!_updatingUi) { _settings.AutoRestoreOnDesktop = _swAutoRestore.Checked; _settings.Save(); } };
            card.Controls.Add(_swAutoRestore);
            card.Controls.Add(CreateLabel("退出游戏还原", 232, 90, LiquidTheme.TextDark));

            _swKeepRunning = CreateToggle(true);
            _swKeepRunning.Location = new Point(356, 86);
            _swKeepRunning.CheckedChanged += (s, e) => { if (!_updatingUi) { _settings.KeepActiveWhileGameRunning = _swKeepRunning.Checked; _settings.Save(); } };
            card.Controls.Add(_swKeepRunning);
            card.Controls.Add(CreateLabel("双屏防闪保持", 412, 90, LiquidTheme.TextDark));

            _lblWatchStatus = CreateLabel("当前窗口 · 检测中", 554, 90, LiquidTheme.AccentMuted, "accent");
            card.Controls.Add(_lblWatchStatus);

            // Clean Add Rule Row
            card.Controls.Add(CreateLabel("进程", 24, 144, LiquidTheme.TextSecondary, "secondary"));
            _cmbProcess = new FlatDropdown();
            _cmbProcess.Location = new Point(66, 138);
            _cmbProcess.Size = new Size(192, 32);
            card.Controls.Add(_cmbProcess);

            LiquidButton btnScan = CreateLiquidButton("扫描", 68, 32, false);
            btnScan.CornerRadius = 10f;
            btnScan.Location = new Point(268, 138);
            btnScan.Click += (s, e) => RefreshRunningProcesses();
            card.Controls.Add(btnScan);

            card.Controls.Add(CreateLabel("预设", 356, 144, LiquidTheme.TextSecondary, "secondary"));
            _cmbBindPreset = new FlatDropdown();
            _cmbBindPreset.Location = new Point(398, 138);
            _cmbBindPreset.Size = new Size(192, 32);
            card.Controls.Add(_cmbBindPreset);

            LiquidButton btnAddBind = CreateLiquidButton("添加绑定", 104, 32, true);
            btnAddBind.CornerRadius = 10f;
            btnAddBind.Location = new Point(604, 138);
            btnAddBind.Click += BtnAddBinding_Click;
            card.Controls.Add(btnAddBind);

            _lvBindings = new ListView();
            _lvBindings.View = View.Details;
            _lvBindings.FullRowSelect = true;
            _lvBindings.CheckBoxes = true;
            _lvBindings.OwnerDraw = true;
            _lvBindings.BackColor = LiquidTheme.BgSurface;
            _lvBindings.ForeColor = LiquidTheme.TextDark;
            _lvBindings.BorderStyle = BorderStyle.None;
            _lvBindings.Location = new Point(24, 190);
            _lvBindings.Size = new Size(775, 348);
            _lvBindings.Columns.Add("游戏进程（勾选启停）", 280);
            _lvBindings.Columns.Add("关联预设", 370);
            _lvBindings.Columns.Add("状态", 125);
            _lvBindings.DrawColumnHeader += (s, e) =>
            {
                using (SolidBrush bg = new SolidBrush(LiquidTheme.BgCard))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                    e.Graphics.DrawLine(bp, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, FontManager.Caption,
                    new Rectangle(e.Bounds.Left + 8, e.Bounds.Top, e.Bounds.Width - 12, e.Bounds.Height),
                    LiquidTheme.TextSecondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            };
            _lvBindings.DrawItem += (s, e) => { e.DrawDefault = true; };
            _lvBindings.DrawSubItem += (s, e) => { e.DrawDefault = true; };
            _lvBindings.ItemChecked += (s, e) =>
            {
                if (_updatingUi) return;
                GameBinding gb = e.Item.Tag as GameBinding;
                if (gb != null)
                {
                    gb.Enabled = e.Item.Checked;
                    e.Item.SubItems[2].Text = gb.Enabled ? "启用" : "停用";
                    PresetManager.SaveGameBindings(_bindingFilePath, _bindings);
                }
            };
            card.Controls.Add(_lvBindings);

            _btnDelBind = CreateLiquidButton("移除选中", 102, 34, false);
            _btnDelBind.CornerRadius = 10f;
            _btnDelBind.Location = new Point(24, 558);
            _btnDelBind.Click += BtnDeleteBinding_Click;
            card.Controls.Add(_btnDelBind);

            _btnDefaultBinds = CreateLiquidButton("恢复默认列表", 126, 34, false);
            _btnDefaultBinds.CornerRadius = 10f;
            _btnDefaultBinds.Location = new Point(140, 558);
            _btnDefaultBinds.Click += (s, e) =>
            {
                _bindings = PresetManager.GetDefaultGameBindings();
                PresetManager.SaveGameBindings(_bindingFilePath, _bindings);
                RefreshBindingsListView();
            };
            card.Controls.Add(_btnDefaultBinds);

            return page;
        }

        private Panel BuildToolsPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = LiquidTheme.BgCanvas;

            // Left Card: Crosshair (404 x 617)
            _cardCross = CreateFlatCard(20, 20, 404, 617, 14f);
            FlatCardPanel cardCross = _cardCross;
            page.Controls.Add(cardCross);
            cardCross.Controls.Add(CreateSectionTitle("屏幕准星", 24, 22));

            _swCrosshair = CreateToggle(false);
            _swCrosshair.Location = new Point(24, 68);
            _swCrosshair.CheckedChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _settings.CrosshairEnabled = _swCrosshair.Checked;
                _settings.Save();
                _crosshairForm.RefreshOverlay(_settings);
            };
            cardCross.Controls.Add(_swCrosshair);
            cardCross.Controls.Add(CreateLabel("开启准星", 82, 72, LiquidTheme.TextDark));

            cardCross.Controls.Add(CreateLabel("样式", 24, 122, LiquidTheme.TextDark));
            _cmbCrossStyle = new FlatDropdown();
            _cmbCrossStyle.Location = new Point(92, 116);
            _cmbCrossStyle.Size = new Size(196, 32);
            _cmbCrossStyle.Items.Add("十字");
            _cmbCrossStyle.Items.Add("圆点");
            _cmbCrossStyle.Items.Add("十字加点");
            _cmbCrossStyle.Items.Add("T 形");
            _cmbCrossStyle.Items.Add("圆环");
            _cmbCrossStyle.SelectedIndexChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _settings.CrosshairType = (CrosshairStyle)_cmbCrossStyle.SelectedIndex;
                _settings.Save();
                _crosshairForm.RefreshOverlay(_settings);
            };
            cardCross.Controls.Add(_cmbCrossStyle);

            cardCross.Controls.Add(CreateLabel("颜色", 24, 172, LiquidTheme.TextDark));
            Color[] quickCols = new Color[]
            {
                Color.FromArgb(72, 128, 255),
                Color.FromArgb(255, 134, 178),
                Color.FromArgb(0, 224, 150),
                Color.FromArgb(255, 68, 92),
                Color.FromArgb(255, 206, 0),
                Color.White
            };
            _crossColorSwatches.Clear();
            for (int i = 0; i < quickCols.Length; i++)
            {
                Color c = quickCols[i];
                FlatColorSwatch sw = new FlatColorSwatch();
                sw.SwatchColor = c;
                sw.Size = new Size(26, 26);
                sw.Location = new Point(92 + i * 30, 168);
                sw.Click += (s, e) => SetCrosshairColor(c);
                _crossColorSwatches.Add(sw);
                cardCross.Controls.Add(sw);
            }

            _pnlCrossColorPreview = new FlatColorSwatch();
            _pnlCrossColorPreview.IsSelected = true;
            _pnlCrossColorPreview.Cursor = Cursors.Default;
            _pnlCrossColorPreview.Location = new Point(276, 168);
            _pnlCrossColorPreview.Size = new Size(26, 26);
            cardCross.Controls.Add(_pnlCrossColorPreview);

            LiquidButton btnPick = CreateLiquidButton("自选", 64, 28, false);
            btnPick.CornerRadius = 10f;
            btnPick.Location = new Point(312, 167);
            btnPick.Click += (s, e) =>
            {
                using (ColorDialog cd = new ColorDialog())
                {
                    cd.Color = _settings.CrosshairColor;
                    if (cd.ShowDialog(this) == DialogResult.OK) SetCrosshairColor(cd.Color);
                }
            };
            cardCross.Controls.Add(btnPick);

            int cy = 228;
            _tbCrossSize = AddSimpleIntSlider(cardCross, cy, "大小", 4, 36, out _lblCrossSizeVal, v => { _settings.CrosshairSize = v; _lblCrossSizeVal.Text = v + " px"; _settings.Save(); _crosshairForm.RefreshOverlay(_settings); });
            cy += 52;
            _tbCrossThick = AddSimpleIntSlider(cardCross, cy, "粗细", 1, 6, out _lblCrossThickVal, v => { _settings.CrosshairThickness = v; _lblCrossThickVal.Text = v + " px"; _settings.Save(); _crosshairForm.RefreshOverlay(_settings); });
            cy += 52;
            _tbCrossGap = AddSimpleIntSlider(cardCross, cy, "间距", 0, 16, out _lblCrossGapVal, v => { _settings.CrosshairGap = v; _lblCrossGapVal.Text = v + " px"; _settings.Save(); _crosshairForm.RefreshOverlay(_settings); });
            cy += 52;
            _tbCrossOpacity = AddSimpleIntSlider(cardCross, cy, "不透明度", 20, 100, out _lblCrossOpacityVal, v => { _settings.CrosshairOpacity = v; _lblCrossOpacityVal.Text = v + "%"; _settings.Save(); _crosshairForm.RefreshOverlay(_settings); });

            // Right Card: General & Hotkeys (403 x 617)
            _cardSys = CreateFlatCard(440, 20, 403, 617, 14f);
            FlatCardPanel cardSys = _cardSys;
            page.Controls.Add(cardSys);
            cardSys.Controls.Add(CreateSectionTitle("通用", 24, 22));

            cardSys.Controls.Add(CreateLabel("外观主题", 24, 72, LiquidTheme.TextDark));
            _btnThemeAuto = CreateLiquidButton("跟随系统", 86, 30, _settings.ThemeMode == AppThemeMode.FollowSystem);
            _btnThemeAuto.CornerRadius = 10f;
            _btnThemeAuto.Location = new Point(102, 67);
            _btnThemeAuto.Click += (s, e) => SetThemeMode(AppThemeMode.FollowSystem);
            cardSys.Controls.Add(_btnThemeAuto);

            _btnThemeLight = CreateLiquidButton("浅色", 64, 30, _settings.ThemeMode == AppThemeMode.Light);
            _btnThemeLight.CornerRadius = 10f;
            _btnThemeLight.Location = new Point(196, 67);
            _btnThemeLight.Click += (s, e) => SetThemeMode(AppThemeMode.Light);
            cardSys.Controls.Add(_btnThemeLight);

            _btnThemeDark = CreateLiquidButton("深色", 64, 30, _settings.ThemeMode == AppThemeMode.Dark);
            _btnThemeDark.CornerRadius = 10f;
            _btnThemeDark.Location = new Point(268, 67);
            _btnThemeDark.Click += (s, e) => SetThemeMode(AppThemeMode.Dark);
            cardSys.Controls.Add(_btnThemeDark);

            _swAutoStart = CreateToggle(false);
            _swAutoStart.Location = new Point(24, 124);
            _swAutoStart.CheckedChanged += (s, e) => { if (!_updatingUi) SetWindowsAutoStart(_swAutoStart.Checked, _swAutoStartSilent.Checked); };
            cardSys.Controls.Add(_swAutoStart);
            cardSys.Controls.Add(CreateLabel("开机自动启动", 82, 128, LiquidTheme.TextDark));

            _swAutoStartSilent = CreateToggle(true);
            _swAutoStartSilent.Location = new Point(24, 172);
            _swAutoStartSilent.CheckedChanged += (s, e) => { if (!_updatingUi && _swAutoStart.Checked) SetWindowsAutoStart(true, _swAutoStartSilent.Checked); };
            cardSys.Controls.Add(_swAutoStartSilent);
            cardSys.Controls.Add(CreateLabel("启动时最小化到托盘", 82, 176, LiquidTheme.TextDark));

            _swOsdToast = CreateToggle(true);
            _swOsdToast.Location = new Point(24, 220);
            _swOsdToast.CheckedChanged += (s, e) => { if (!_updatingUi) { _settings.ShowOsdToast = _swOsdToast.Checked; _settings.Save(); } };
            cardSys.Controls.Add(_swOsdToast);
            cardSys.Controls.Add(CreateLabel("切换时显示顶部提示", 82, 224, LiquidTheme.TextDark));

            cardSys.Controls.Add(CreateSectionTitle("快捷键", 24, 294));
            string[,] hkRows = new string[,]
            {
                { "Ctrl + F5", "开启或暂停滤镜" },
                { "Ctrl + Alt + R", "还原默认色彩" },
                { "Ctrl + Alt + X", "开启或隐藏准星" },
                { "Ctrl + Alt + 1~4", "快速切换常用预设" }
            };
            int hy = 340;
            for (int i = 0; i < hkRows.GetLength(0); i++)
            {
                SmoothLabel lblKey = new SmoothLabel();
                lblKey.Text = hkRows[i, 0];
                lblKey.Font = FontManager.Value;
                lblKey.ForeColor = LiquidTheme.TextDark;
                lblKey.BackColor = LiquidTheme.BgCard;
                lblKey.Location = new Point(24, hy);
                lblKey.Size = new Size(148, 24);
                cardSys.Controls.Add(lblKey);

                SmoothLabel lblDesc = new SmoothLabel();
                lblDesc.Text = hkRows[i, 1];
                lblDesc.Font = FontManager.Body;
                lblDesc.ForeColor = LiquidTheme.TextSecondary;
                lblDesc.BackColor = LiquidTheme.BgCard;
                lblDesc.Tag = "secondary";
                lblDesc.Location = new Point(176, hy);
                lblDesc.Size = new Size(204, 24);
                cardSys.Controls.Add(lblDesc);
                hy += 42;
            }

            return page;
        }

        private Panel BuildAboutPage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = LiquidTheme.BgCanvas;

            _aboutCanvas = new AboutPagePanel();
            _aboutCanvas.LogoDark = _logoDarkImg;
            _aboutCanvas.LogoLight = _logoLightImg;
            _aboutCanvas.AuthorAvatar = _avatarImg;
            _aboutCanvas.AppName = "毛豆滤镜小助手";
            _aboutCanvas.VersionText = GetAppVersionString();
            _aboutCanvas.AuthorText = "Maodu";
            _aboutCanvas.QqText = "554330073";
            _aboutCanvas.CopyQqClicked += (s, e) =>
            {
                try
                {
                    Clipboard.SetText("554330073");
                    ShowToast("已复制 QQ · 554330073", LiquidTheme.ToggleActive);
                }
                catch { }
            };
            _aboutCanvas.UpdateActionClicked += (s, e) => OnAboutUpdateActionClicked();
            page.Controls.Add(_aboutCanvas);

            return page;
        }

        private void OnAboutUpdateActionClicked()
        {
            if (_aboutCanvas == null) return;

            // If update is already detected & ready, start downloading and hot-swapping!
            if (_aboutCanvas.UpdateState == 3 && _pendingUpdate != null && !string.IsNullOrEmpty(_pendingUpdate.DownloadUrl))
            {
                _aboutCanvas.UpdateState = 4;
                _aboutCanvas.DownloadProgress = 0;
                _aboutCanvas.UpdateButtonText = "正在下载更新... 0%";
                _aboutCanvas.UpdateSubText = "下载完成后将自动热替换并重启 MD Filter";
                _aboutCanvas.Invalidate();

                UpdateManager.DownloadAndInstallAsync(
                    _pendingUpdate.DownloadUrl,
                    _pendingUpdate.Sha256,
                    pct =>
                    {
                        if (!this.IsDisposed && this.IsHandleCreated)
                        {
                            this.BeginInvoke(new Action(() =>
                            {
                                _aboutCanvas.DownloadProgress = pct;
                                _aboutCanvas.UpdateButtonText = "正在下载更新... " + pct + "%";
                                _aboutCanvas.Invalidate();
                            }));
                        }
                    },
                    err =>
                    {
                        if (!this.IsDisposed && this.IsHandleCreated)
                        {
                            this.BeginInvoke(new Action(() =>
                            {
                                _aboutCanvas.UpdateState = 5;
                                _aboutCanvas.UpdateButtonText = "重试检查更新";
                                _aboutCanvas.UpdateSubText = err;
                                _aboutCanvas.Invalidate();
                            }));
                        }
                    },
                    () =>
                    {
                        if (!this.IsDisposed && this.IsHandleCreated)
                        {
                            this.BeginInvoke(new Action(() =>
                            {
                                _aboutCanvas.UpdateButtonText = "下载完成，正在热更新重启...";
                                _aboutCanvas.Invalidate();
                                _realExit = true;
                                this.Close();
                            }));
                        }
                    });
                return;
            }

            // Otherwise, check GitHub latest release
            _pendingUpdate = null;
            _aboutCanvas.UpdateState = 1;
            _aboutCanvas.UpdateButtonText = "正在检查最新版本...";
            _aboutCanvas.UpdateSubText = "";
            _aboutCanvas.Invalidate();

            UpdateManager.CheckForUpdateAsync(info =>
            {
                if (this.IsDisposed || !this.IsHandleCreated) return;
                this.BeginInvoke(new Action(() =>
                {
                    if (!string.IsNullOrEmpty(info.ErrorMessage))
                    {
                        _aboutCanvas.UpdateState = 5;
                        _aboutCanvas.UpdateButtonText = "检查失败 · 点击重试";
                        _aboutCanvas.UpdateSubText = info.ErrorMessage;
                    }
                    else if (info.HasUpdate)
                    {
                        _pendingUpdate = info;
                        _aboutCanvas.UpdateState = 3;
                        _aboutCanvas.UpdateButtonText = "发现新版本 " + info.LatestTag + " · 立即热更新";
                        _aboutCanvas.UpdateSubText = string.IsNullOrEmpty(info.Summary) ? "点击开始下载并自动替换重启" : info.Summary;
                        ShowToast("发现新版本 " + info.LatestTag, LiquidTheme.ToggleActive);
                    }
                    else
                    {
                        _aboutCanvas.UpdateState = 2;
                        _aboutCanvas.UpdateButtonText = "已是最新版本 (" + GetAppVersionString() + ")";
                        _aboutCanvas.UpdateSubText = "最新发行版：" + info.LatestTag;
                    }
                    _aboutCanvas.Invalidate();
                }));
            });
        }

        private Label CreateSectionTitle(string text, int x, int y)
        {
            SmoothLabel l = new SmoothLabel();
            l.Text = text;
            l.Font = FontManager.SectionTitle;
            l.ForeColor = LiquidTheme.TextDark;
            l.BackColor = LiquidTheme.BgCard;
            l.Location = new Point(x, y);
            l.AutoSize = true;
            return l;
        }

        private Label CreateLabel(string text, int x, int y, Color col, string roleTag = null)
        {
            SmoothLabel l = new SmoothLabel();
            l.Text = text;
            l.Font = FontManager.Body;
            l.ForeColor = col;
            l.BackColor = LiquidTheme.BgCard;
            if (roleTag != null) l.Tag = roleTag;
            l.Location = new Point(x, y);
            l.AutoSize = true;
            return l;
        }

        private DarkSlider AddSimpleIntSlider(Panel parent, int y, string labelText, int min, int max, out Label valLbl, Action<int> onChanged)
        {
            parent.Controls.Add(CreateLabel(labelText, 24, y + 4, LiquidTheme.TextDark));

            DarkSlider bar = new DarkSlider();
            bar.Minimum = min;
            bar.Maximum = max;
            bar.DefaultValue = min;
            bar.Location = new Point(96, y + 2);
            bar.Size = new Size(226, 26);
            parent.Controls.Add(bar);

            SmoothLabel vLbl = new SmoothLabel();
            vLbl.ForeColor = LiquidTheme.TextDark;
            vLbl.BackColor = LiquidTheme.BgCard;
            vLbl.Font = FontManager.Value;
            vLbl.TextAlign = ContentAlignment.MiddleRight;
            vLbl.Location = new Point(328, y + 4);
            vLbl.Size = new Size(56, 22);
            parent.Controls.Add(vLbl);
            valLbl = vLbl;

            bar.ValueChanged += (s, e) => { if (!_updatingUi) onChanged((int)Math.Round(bar.Value)); };
            return bar;
        }

        private int AddSliderRow(Panel parent, int y, string labelText, double min, double max, double defVal,
            bool isDvc, bool isGamma,
            Func<FilterParams, double> getter, Action<FilterParams, double> setter, Func<double, string> formatter)
        {
            SmoothLabel lbl = new SmoothLabel();
            lbl.Text = labelText;
            lbl.Font = FontManager.Body;
            lbl.ForeColor = LiquidTheme.TextDark;
            lbl.BackColor = LiquidTheme.BgCard;
            lbl.Location = new Point(22, y + 4);
            lbl.Size = new Size(88, 22);
            lbl.Cursor = Cursors.Hand;
            parent.Controls.Add(lbl);

            DarkSlider bar = new DarkSlider();
            bar.Minimum = min;
            bar.Maximum = max;
            bar.DefaultValue = defVal;
            bar.Value = defVal;
            bar.Location = new Point(116, y + 2);
            bar.Size = new Size(358, 26);
            parent.Controls.Add(bar);

            SmoothLabel valLbl = new SmoothLabel();
            valLbl.ForeColor = LiquidTheme.TextDark;
            valLbl.BackColor = LiquidTheme.BgCard;
            valLbl.Font = FontManager.Value;
            valLbl.TextAlign = ContentAlignment.MiddleRight;
            valLbl.Location = new Point(478, y + 4);
            valLbl.Size = new Size(60, 22);
            parent.Controls.Add(valLbl);

            SliderBinding binding = new SliderBinding();
            binding.Bar = bar;
            binding.ValLabel = valLbl;
            binding.Min = min;
            binding.Max = max;
            binding.DefaultVal = defVal;
            binding.IsDvc = isDvc;
            binding.IsGamma = isGamma;
            binding.Getter = getter;
            binding.Setter = setter;
            binding.Formatter = formatter;
            _sliders.Add(binding);

            bar.ValueChanged += (s, e) =>
            {
                if (_updatingUi) return;
                double v = bar.Value;
                binding.Setter(_current, v);
                binding.ValLabel.Text = binding.Formatter(v);
                ApplyLiveFilter(binding.IsDvc, binding.IsGamma);
                ScheduleCustomPresetAutoSave();
            };

            lbl.DoubleClick += (s, e) =>
            {
                binding.Setter(_current, binding.DefaultVal);
                SyncControlsFromParams();
                ApplyLiveFilter(binding.IsDvc, binding.IsGamma);
                ScheduleCustomPresetAutoSave();
            };

            return y + 34;
        }

        private void SelectRgbChannel(int ch)
        {
            _activeRgbChannel = ch;
            _btnChR.IsPrimary = (ch == 0);
            _btnChG.IsPrimary = (ch == 1);
            _btnChB.IsPrimary = (ch == 2);
            _btnChR.Invalidate(); _btnChG.Invalidate(); _btnChB.Invalidate();
            SyncRgbSlider();
        }

        private void SyncRgbSlider()
        {
            if (_rgbSlider == null) return;
            _updatingUi = true;
            double v = (_activeRgbChannel == 0) ? _current.RedGain : ((_activeRgbChannel == 1) ? _current.GreenGain : _current.BlueGain);
            _rgbSlider.Value = v;
            UpdateRgbValueLabel();
            _updatingUi = false;
        }

        private void UpdateRgbValueLabel()
        {
            if (_lblRgbVal == null) return;
            string prefix = (_activeRgbChannel == 0) ? "R " : ((_activeRgbChannel == 1) ? "G " : "B ");
            double v = (_activeRgbChannel == 0) ? _current.RedGain : ((_activeRgbChannel == 1) ? _current.GreenGain : _current.BlueGain);
            _lblRgbVal.Text = prefix + (v * 100).ToString("F0") + "%";
        }

        private ContextMenuStrip CreateFlatMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new FlatMenuRenderer();
            menu.BackColor = LiquidTheme.BgCard;
            menu.ForeColor = LiquidTheme.TextDark;
            menu.DropShadowEnabled = false;
            menu.ShowImageMargin = false;
            menu.Font = FontManager.Body;
            return menu;
        }

        private void BtnExportMenu_Click(object sender, EventArgs e)
        {
            ContextMenuStrip menu = CreateFlatMenu();
            menu.Items.Add("复制滤镜分享码 (发给好友)", null, (s, ev) => CopyShareCode());
            menu.Items.Add("导入滤镜分享码 (MD4-...)", null, (s, ev) => ImportShareCode());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("导出 ReShade 配置 (.ini)", null, (s, ev) => ExportReShade());
            menu.Items.Add("导出 3D LUT (.cube)", null, (s, ev) => ExportCube());
            menu.Show(Cursor.Position);
        }

        private void CopyShareCode()
        {
            try
            {
                string code = PresetManager.EncodeShareCode(_current);
                Clipboard.SetText(code);
                ShowToast("已复制分享码，发给好友即可 1 秒复刻", LiquidTheme.SkyBlue);
            }
            catch { }
        }

        private void ImportShareCode()
        {
            string clip = "";
            try { if (Clipboard.ContainsText()) clip = Clipboard.GetText().Trim(); } catch { }
            if (!clip.StartsWith("MD4-", StringComparison.OrdinalIgnoreCase)) clip = "";

            string input = PromptForName("导入滤镜分享码", "粘贴 MD4- 开头的滤镜分享码：", clip);
            if (string.IsNullOrWhiteSpace(input)) return;

            FilterParams imported;
            if (!PresetManager.TryDecodeShareCode(input, out imported))
            {
                MessageBox.Show("分享码格式无效，请检查是否完整复制了 MD4- 开头的代码。", "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int existing = _presets.FindIndex(p => !p.IsBuiltIn && string.Equals(p.Name, imported.Name, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0) _presets[existing] = imported;
            else _presets.Add(imported);

            _current = imported.Clone(imported.Name, false);
            _settings.LastPresetName = _current.Name;
            _settings.FilterEnabled = true;
            _settings.Save();
            PresetManager.SaveCustomPresets(_presetFilePath, _presets);
            LoadPresetList();
            RefreshBindingPresetDropdown();
            SyncControlsFromParams();
            ApplyLiveFilter(true, true);
            ShowToast("已导入并应用 · " + imported.Name, LiquidTheme.SkyBlue);
        }

        private void ExportReShade()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出 ReShade 配置";
                dlg.Filter = "ReShade (*.ini)|*.ini";
                dlg.FileName = "MaoduFilter.ini";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    PresetManager.ExportReShadeIni(dlg.FileName, _current);
                    ShowToast("已导出 ReShade 配置", LiquidTheme.SkyBlue);
                }
            }
        }

        private void ExportCube()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出 3D LUT";
                dlg.Filter = "3D LUT (*.cube)|*.cube";
                dlg.FileName = "MaoduFilter.cube";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    PresetManager.ExportCubeLut(dlg.FileName, _current);
                    ShowToast("已导出 3D LUT", LiquidTheme.SkyBlue);
                }
            }
        }

        private void SetCrosshairColor(Color c)
        {
            _settings.CrosshairColor = c;
            UpdateCrosshairSwatchSelection(c);
            _settings.Save();
            _crosshairForm.RefreshOverlay(_settings);
        }

        private void UpdateCrosshairSwatchSelection(Color c)
        {
            if (_pnlCrossColorPreview != null)
            {
                _pnlCrossColorPreview.SwatchColor = c;
                _pnlCrossColorPreview.Invalidate();
            }
            foreach (FlatColorSwatch sw in _crossColorSwatches)
            {
                sw.IsSelected = (sw.SwatchColor.ToArgb() == c.ToArgb());
                sw.Invalidate();
            }
        }

        private bool IsWindowsAutoStartEnabled(out bool isSilent, out string regVal)
        {
            isSilent = true;
            regVal = "";
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(STARTUP_REG_KEY, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(STARTUP_APP_NAME);
                    if (val == null) return false;
                    regVal = val.ToString();
                    isSilent = regVal.IndexOf("--minimized", StringComparison.OrdinalIgnoreCase) >= 0;
                    return !string.IsNullOrEmpty(regVal);
                }
            }
            catch { return false; }
        }

        private void SyncAutoStartPathIfEnabled()
        {
            bool silent;
            string currentReg;
            if (IsWindowsAutoStartEnabled(out silent, out currentReg))
            {
                string expected = "\"" + Application.ExecutablePath + "\"" + (silent ? " --minimized" : "");
                if (!string.Equals(currentReg, expected, StringComparison.OrdinalIgnoreCase))
                    SetWindowsAutoStart(true, silent);
            }
        }

        private void SetWindowsAutoStart(bool enable, bool silentMinimized)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(STARTUP_REG_KEY, true))
                {
                    if (key == null) return;
                    if (enable)
                        key.SetValue(STARTUP_APP_NAME, "\"" + Application.ExecutablePath + "\"" + (silentMinimized ? " --minimized" : ""));
                    else
                        key.DeleteValue(STARTUP_APP_NAME, false);
                }
            }
            catch { }
        }

        private void UpdateAutoStartLabel()
        {
            // Status is communicated directly by the toggle switches
        }

        private void InitializeTray()
        {
            _trayIcon = new NotifyIcon();
            _trayIcon.Text = "MD Filter · 零帧损运行中";
            _trayIcon.Icon = this.Icon ?? SystemIcons.Application;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += (s, e) => RestoreFromTray();

            ContextMenuStrip menu = CreateFlatMenu();
            menu.Items.Add("打开", null, (s, e) => RestoreFromTray());
            menu.Items.Add("开关滤镜 (Ctrl+F5)", null, (s, e) => ToggleFilterEnabled(true));
            menu.Items.Add("开关准星 (Ctrl+Alt+X)", null, (s, e) => ToggleCrosshair(true));
            menu.Items.Add("还原默认", null, (s, e) => ResetToDefault(true));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => { _realExit = true; this.Close(); });
            _trayIcon.ContextMenuStrip = menu;
        }

        private void RestoreFromTray()
        {
            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.Activate();
            RefreshMonitorHz();
            _previewDirty = true;
            LiquidTheme.RequestFrame();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_btnMax != null)
            {
                _btnMax.IsMaximized = (this.WindowState == FormWindowState.Maximized);
                _btnMax.Invalidate();
            }

            if (this.WindowState == FormWindowState.Minimized)
            {
                // Minimize to Windows taskbar cleanly (do NOT Hide) and pause VSync for 0% CPU in games
                if (_vsyncDriver != null) _vsyncDriver.Pause();
                _startMinimized = false;
            }
            else
            {
                LayoutWorkspace();
                _previewDirty = true;
                LiquidTheme.RequestFrame();
            }
        }

        private void LayoutWorkspace()
        {
            if (_sidebarPanel == null || _topBar == null || _contentHost == null) return;
            int w = Math.Max(900, this.ClientSize.Width);
            int h = Math.Max(620, this.ClientSize.Height);

            this.SuspendLayout();
            try
            {
                // Sidebar & Dividers
                int sideW = 216;
                int topH = 62;
                _sidebarPanel.Bounds = new Rectangle(0, 0, sideW, h);
                if (_statusCard != null) _statusCard.Location = new Point(12, h - 84);
                if (_sepVert != null) _sepVert.Bounds = new Rectangle(sideW, 0, 1, h);

                int rw = w - sideW - 1;
                int rh = h - topH - 1;
                _topBar.Bounds = new Rectangle(sideW + 1, 0, rw, topH);
                if (_sepTopHeader != null) _sepTopHeader.Bounds = new Rectangle(sideW + 1, topH, rw, 1);
                _contentHost.Bounds = new Rectangle(sideW + 1, topH + 1, rw, rh);

                // TopBar right-aligned controls
                if (_btnClose != null) _btnClose.Location = new Point(rw - 46, 15);
                if (_btnMax != null) _btnMax.Location = new Point(rw - 84, 15);
                if (_btnMin != null) _btnMin.Location = new Point(rw - 122, 15);
                if (_swMasterFilter != null) _swMasterFilter.Location = new Point(rw - 188, 18);
                if (_btnCompare != null) _btnCompare.Location = new Point(rw - 274, 15);

                int innerW = rw - 40;
                int innerH = rh - 40;

                // Page 1: Filter responsive layout
                if (_filterLeftCard != null)
                {
                    _filterLeftCard.Bounds = new Rectangle(20, 20, 248, innerH);
                    if (_hkKeycapBox != null) _hkKeycapBox.Location = new Point(16, innerH - 51);
                    if (_lblHkHint != null) _lblHkHint.Location = new Point(18, innerH - 77);
                    if (_lblHkTitle != null) _lblHkTitle.Location = new Point(18, innerH - 99);
                    int btnY = innerH - 147;
                    if (_btnSavePreset != null) _btnSavePreset.Location = new Point(16, btnY);
                    if (_btnDelPreset != null) _btnDelPreset.Location = new Point(91, btnY);
                    if (_btnSharePreset != null) _btnSharePreset.Location = new Point(166, btnY);
                    if (_presetList != null) _presetList.Size = new Size(216, Math.Max(140, btnY - 102));
                }

                int rx = 284;
                int rightW = Math.Max(460, innerW - 264);
                int subH = Math.Max(480, innerH - 42);
                if (_btnCaptureScreen != null) _btnCaptureScreen.Location = new Point(rx + rightW - 114, 20);

                if (_panelShowcase != null)
                {
                    _panelShowcase.Bounds = new Rectangle(rx, 62, rightW, subH);
                    if (_cardSpec != null)
                    {
                        _cardSpec.Bounds = new Rectangle(0, 0, rightW, 44);
                        int mid = rightW / 2;
                        if (_lblCpuVal != null) _lblCpuVal.Size = new Size(Math.Max(80, mid - 74), 18);
                        if (_lblGpuTag != null) _lblGpuTag.Location = new Point(mid - 4, 13);
                        if (_lblGpuVal != null)
                        {
                            _lblGpuVal.Location = new Point(mid + 30, 13);
                            _lblGpuVal.Size = new Size(Math.Max(80, rightW - mid - 46), 18);
                        }
                    }
                    int botH = 151;
                    int prevH = Math.Max(220, subH - 56 - botH - 12);
                    if (_cardPreview != null)
                    {
                        _cardPreview.Bounds = new Rectangle(0, 56, rightW, prevH);
                        if (_filterPreview != null) _filterPreview.Bounds = new Rectangle(12, 12, rightW - 24, prevH - 24);
                    }
                    if (_cardBottom != null)
                    {
                        _cardBottom.Bounds = new Rectangle(0, 56 + prevH + 12, rightW, botH);
                        if (_curvePanel != null) _curvePanel.Location = new Point(rightW - 227, 14);
                        if (_lblPresetDesc != null) _lblPresetDesc.Size = new Size(Math.Max(180, rightW - 260), 42);
                    }
                }

                if (_panelTune != null)
                {
                    _panelTune.Bounds = new Rectangle(rx, 62, rightW, subH);
                    int gap = 12;
                    int c1H = Math.Max(176, (subH - gap * 2) / 3);
                    int c2H = Math.Max(180, (subH - gap * 2) / 3);
                    int c3H = Math.Max(185, subH - c1H - c2H - gap * 2);
                    if (_cardBasic != null) _cardBasic.Bounds = new Rectangle(0, 0, rightW, c1H);
                    if (_cardTone != null) _cardTone.Bounds = new Rectangle(0, c1H + gap, rightW, c2H);
                    if (_cardColor != null) _cardColor.Bounds = new Rectangle(0, c1H + c2H + gap * 2, rightW, c3H);

                    int sliderW = Math.Max(200, rightW - 200);
                    int valX = 116 + sliderW + 4;
                    foreach (SliderBinding b in _sliders)
                    {
                        b.Bar.Width = sliderW;
                        b.ValLabel.Location = new Point(valX, b.ValLabel.Location.Y);
                    }
                    if (_rgbSlider != null) _rgbSlider.Width = sliderW;
                    if (_lblRgbVal != null) _lblRgbVal.Location = new Point(valX, _lblRgbVal.Location.Y);
                    if (_lblTuneTip != null) _lblTuneTip.Location = new Point(rightW - 136, _lblTuneTip.Location.Y);
                }

                // Page 2: Games responsive layout
                if (_gamesCard != null)
                {
                    _gamesCard.Bounds = new Rectangle(20, 20, innerW, innerH);
                    int lvW = innerW - 48;
                    int lvH = Math.Max(200, innerH - 266);
                    if (_lvBindings != null)
                    {
                        _lvBindings.Bounds = new Rectangle(24, 190, lvW, lvH);
                        if (_lvBindings.Columns.Count >= 3)
                        {
                            _lvBindings.Columns[0].Width = (int)(lvW * 0.36);
                            _lvBindings.Columns[1].Width = (int)(lvW * 0.48);
                            _lvBindings.Columns[2].Width = Math.Max(80, lvW - _lvBindings.Columns[0].Width - _lvBindings.Columns[1].Width - 6);
                        }
                    }
                    int botY = innerH - 58;
                    if (_btnDelBind != null) _btnDelBind.Location = new Point(24, botY);
                    if (_btnDefaultBinds != null) _btnDefaultBinds.Location = new Point(140, botY);
                }

                // Page 3: Settings responsive layout
                if (_cardCross != null && _cardSys != null)
                {
                    int halfW = (innerW - 16) / 2;
                    _cardCross.Bounds = new Rectangle(20, 20, halfW, innerH);
                    _cardSys.Bounds = new Rectangle(20 + halfW + 16, 20, innerW - halfW - 16, innerH);

                    int csW = Math.Max(160, halfW - 178);
                    int cvX = 96 + csW + 6;
                    DarkSlider[] csBars = new DarkSlider[] { _tbCrossSize, _tbCrossThick, _tbCrossGap, _tbCrossOpacity };
                    Label[] csLbls = new Label[] { _lblCrossSizeVal, _lblCrossThickVal, _lblCrossGapVal, _lblCrossOpacityVal };
                    for (int i = 0; i < csBars.Length; i++)
                    {
                        if (csBars[i] != null) csBars[i].Width = csW;
                        if (csLbls[i] != null) csLbls[i].Location = new Point(cvX, csLbls[i].Location.Y);
                    }
                }
            }
            finally
            {
                this.ResumeLayout(true);
            }
        }

        private FilterParams FindPresetByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (FilterParams p in _presets)
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        private void LoadPresetList()
        {
            _updatingUi = true;
            _presetList.Items.Clear();
            int selIdx = 0;
            for (int i = 0; i < _presets.Count; i++)
            {
                FilterParams p = _presets[i];
                _presetList.Items.Add(p.IsBuiltIn ? p.Name : "★ " + p.Name);
                if (string.Equals(p.Name, _current.Name, StringComparison.OrdinalIgnoreCase)) selIdx = i;
            }
            if (_presetList.Items.Count > 0) _presetList.SetSelectedIndexQuiet(selIdx);
            _presetList.RefreshItems();
            _updatingUi = false;
        }

        private void SelectPresetInListQuiet(string presetName)
        {
            _updatingUi = true;
            for (int i = 0; i < _presets.Count; i++)
            {
                if (string.Equals(_presets[i].Name, presetName, StringComparison.OrdinalIgnoreCase))
                {
                    _presetList.SetSelectedIndexQuiet(i);
                    break;
                }
            }
            _updatingUi = false;
        }

        private void RefreshBindingPresetDropdown()
        {
            _cmbBindPreset.Items.Clear();
            foreach (FilterParams p in _presets) _cmbBindPreset.Items.Add(p.Name);
            if (_cmbBindPreset.Items.Count > 1) _cmbBindPreset.SetSelectedIndexQuiet(1);
            else if (_cmbBindPreset.Items.Count > 0) _cmbBindPreset.SetSelectedIndexQuiet(0);
        }

        private void RefreshRunningProcesses()
        {
            string prev = _cmbProcess.SelectedText;
            _cmbProcess.Items.Clear();
            int matchIdx = 0;
            List<string> procs = ForegroundProcessHelper.GetRunningWindowedProcesses();
            for (int i = 0; i < procs.Count; i++)
            {
                _cmbProcess.Items.Add(procs[i]);
                if (!string.IsNullOrEmpty(prev) && string.Equals(procs[i], prev, StringComparison.OrdinalIgnoreCase))
                    matchIdx = i;
            }
            _cmbProcess.SetSelectedIndexQuiet(_cmbProcess.Items.Count > 0 ? matchIdx : -1);
        }

        private void RefreshBindingsListView()
        {
            _updatingUi = true;
            _lvBindings.Items.Clear();
            foreach (GameBinding b in _bindings)
            {
                ListViewItem item = new ListViewItem(b.ProcessName + ".exe");
                item.Checked = b.Enabled;
                item.SubItems.Add(b.PresetName);
                item.SubItems.Add(b.Enabled ? "启用" : "停用");
                item.Tag = b;
                _lvBindings.Items.Add(item);
            }
            _updatingUi = false;
        }

        private void BtnAddBinding_Click(object sender, EventArgs e)
        {
            string proc = _cmbProcess.SelectedText.Trim();
            if (proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) proc = proc.Substring(0, proc.Length - 4);
            string presetName = _cmbBindPreset.SelectedText;
            if (string.IsNullOrEmpty(proc) || string.IsNullOrEmpty(presetName)) return;

            int idx = _bindings.FindIndex(b => string.Equals(b.ProcessName, proc, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) _bindings[idx] = new GameBinding(proc, presetName, true);
            else _bindings.Add(new GameBinding(proc, presetName, true));

            PresetManager.SaveGameBindings(_bindingFilePath, _bindings);
            RefreshBindingsListView();
        }

        private void BtnDeleteBinding_Click(object sender, EventArgs e)
        {
            if (_lvBindings.SelectedItems.Count == 0) return;
            GameBinding b = _lvBindings.SelectedItems[0].Tag as GameBinding;
            if (b != null)
            {
                _bindings.Remove(b);
                PresetManager.SaveGameBindings(_bindingFilePath, _bindings);
                RefreshBindingsListView();
            }
        }

        private void ScheduleCustomPresetAutoSave()
        {
            if (_current == null || _current.IsBuiltIn) return;
            _customPresetDirty = true;
            if (_autoSaveTimer != null)
            {
                _autoSaveTimer.Stop();
                _autoSaveTimer.Start();
            }
        }

        private void FlushCustomPresetAutoSave()
        {
            if (!_customPresetDirty || _current == null || _current.IsBuiltIn) return;
            _customPresetDirty = false;
            int idx = _presets.FindIndex(p => !p.IsBuiltIn && string.Equals(p.Name, _current.Name, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                _presets[idx] = _current.Clone(_current.Name, false);
                PresetManager.SaveCustomPresets(_presetFilePath, _presets);
            }
        }

        private void PresetList_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;
            int idx = _presetList.IndexFromPoint(e.Location);
            if (idx < 0 || idx >= _presets.Count) return;
            _presetList.SelectedIndex = idx;

            FilterParams target = _presets[idx];
            ContextMenuStrip menu = CreateFlatMenu();
            menu.Items.Add("复制滤镜分享码", null, (s, ev) => CopyShareCode());
            if (!target.IsBuiltIn)
            {
                menu.Items.Add("重命名预设", null, (s, ev) =>
                {
                    string newName = PromptForName("重命名自定义预设", "输入新名称：", target.Name);
                    if (string.IsNullOrWhiteSpace(newName)) return;
                    newName = newName.Trim();
                    target.Name = newName;
                    _current.Name = newName;
                    _settings.LastPresetName = newName;
                    _settings.Save();
                    PresetManager.SaveCustomPresets(_presetFilePath, _presets);
                    LoadPresetList();
                    RefreshBindingPresetDropdown();
                    ShowToast("已重命名为 · " + newName, LiquidTheme.SkyBlue);
                });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("删除此预设", null, (s, ev) => BtnDelPreset_Click(s, ev));
            }
            menu.Show(_presetList, e.Location);
        }

        private void PresetList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            int idx = _presetList.SelectedIndex;
            if (idx < 0 || idx >= _presets.Count) return;

            // Flush any pending tweaks to the previous custom preset before switching!
            FlushCustomPresetAutoSave();

            FilterParams picked = _presets[idx];
            _autoSwitchedActive = false;
            _activeAutoGame = "";
            _current = picked.Clone(picked.Name, picked.IsBuiltIn);
            _settings.LastPresetName = _current.Name;
            if (!_settings.FilterEnabled && !_current.IsIdentity())
            {
                _settings.FilterEnabled = true;
                _updatingUi = true;
                _swMasterFilter.SetCheckedQuiet(true);
                _updatingUi = false;
            }
            _settings.Save();
            SyncControlsFromParams();
            ApplyLiveFilter(true, true);
        }

        private void SyncControlsFromParams()
        {
            _updatingUi = true;
            foreach (SliderBinding b in _sliders)
            {
                double val = b.Getter(_current);
                b.Bar.Value = val;
                b.ValLabel.Text = b.Formatter(val);
            }
            _cmbStyle.SetSelectedIndexQuiet((int)_current.Style);
            if (_lblPresetDesc != null)
                _lblPresetDesc.Text = string.IsNullOrEmpty(_current.Description) ? "自定义滤镜参数" : _current.Description;
            _updatingUi = false;
            SyncRgbSlider();
        }

        private void SyncSettingsControls()
        {
            _updatingUi = true;
            _swMasterFilter.SetCheckedQuiet(_settings.FilterEnabled);
            if (_swQuickFilter != null) _swQuickFilter.SetCheckedQuiet(_settings.FilterEnabled);
            _swAutoSwitch.SetCheckedQuiet(_settings.AutoGameSwitch);
            _swAutoRestore.SetCheckedQuiet(_settings.AutoRestoreOnDesktop);
            _swKeepRunning.SetCheckedQuiet(_settings.KeepActiveWhileGameRunning);
            _swOsdToast.SetCheckedQuiet(_settings.ShowOsdToast);

            bool silent;
            string regVal;
            bool autoEn = IsWindowsAutoStartEnabled(out silent, out regVal);
            _swAutoStart.SetCheckedQuiet(autoEn);
            _swAutoStartSilent.SetCheckedQuiet(silent);
            UpdateAutoStartLabel();

            _swCrosshair.SetCheckedQuiet(_settings.CrosshairEnabled);
            _cmbCrossStyle.SetSelectedIndexQuiet((int)_settings.CrosshairType);
            UpdateCrosshairSwatchSelection(_settings.CrosshairColor);
            _tbCrossSize.Value = _settings.CrosshairSize;
            _lblCrossSizeVal.Text = _settings.CrosshairSize + " px";
            _tbCrossThick.Value = _settings.CrosshairThickness;
            _lblCrossThickVal.Text = _settings.CrosshairThickness + " px";
            _tbCrossGap.Value = _settings.CrosshairGap;
            _lblCrossGapVal.Text = _settings.CrosshairGap + " px";
            _tbCrossOpacity.Value = _settings.CrosshairOpacity;
            _lblCrossOpacityVal.Text = _settings.CrosshairOpacity + "%";
            _updatingUi = false;
        }

        private void ApplyLiveFilter(bool dvcChanged, bool gammaChanged)
        {
            if (dvcChanged || gammaChanged)
                _engine.ApplyAsync(_current, _settings.FilterEnabled, dvcChanged, gammaChanged);
            _previewDirty = true;
            LiquidTheme.RequestFrame();
            UpdateStatusText();
        }

        private void ToggleFilterEnabled(bool toast)
        {
            _settings.FilterEnabled = !_settings.FilterEnabled;
            _settings.Save();
            _updatingUi = true;
            _swMasterFilter.SetCheckedQuiet(_settings.FilterEnabled);
            if (_swQuickFilter != null) _swQuickFilter.SetCheckedQuiet(_settings.FilterEnabled);
            _updatingUi = false;
            ApplyLiveFilter(true, true);
            if (toast) ShowToast(_settings.FilterEnabled ? "滤镜已开启 · " + _current.Name : "滤镜已暂停", LiquidTheme.SkyBlue);
        }

        private void ToggleCrosshair(bool toast)
        {
            _settings.CrosshairEnabled = !_settings.CrosshairEnabled;
            _updatingUi = true;
            _swCrosshair.SetCheckedQuiet(_settings.CrosshairEnabled);
            _updatingUi = false;
            _settings.Save();
            _crosshairForm.RefreshOverlay(_settings);
            if (toast) ShowToast(_settings.CrosshairEnabled ? "准星已开启" : "准星已隐藏", LiquidTheme.SkyBlue);
        }

        private void ResetToDefault(bool toast)
        {
            _autoSwitchedActive = false;
            _activeAutoGame = "";
            _current.ResetToDefault();
            _current.Name = _presets[0].Name;
            _settings.LastPresetName = _current.Name;
            _settings.Save();
            SelectPresetInListQuiet(_current.Name);
            SyncControlsFromParams();
            ApplyLiveFilter(true, true);
            if (toast) ShowToast("已还原默认色彩", LiquidTheme.BlushPink);
        }

        private void UpdateStatusText()
        {
            if (_statusCard != null && _current != null && _settings != null)
            {
                _statusCard.PresetName = _settings.FilterEnabled && _engine != null && _engine.AdvancedColor
                    ? "HDR/高级色彩 · 色阶暂停" : _settings.FilterEnabled && _engine != null && !_engine.IsGammaReady
                    ? "色阶不可用 · 请切至 SDR" : _current.Name;
                _statusCard.IsActive = _settings.FilterEnabled;
                _statusCard.Invalidate();
            }
        }

        private void BtnSavePreset_Click(object sender, EventArgs e)
        {
            FlushCustomPresetAutoSave();
            int customCount = 0;
            foreach (FilterParams fp in _presets) if (!fp.IsBuiltIn) customCount++;

            string name = PromptForName("新建自定义预设", "输入自定义预设名称（创建后自动保存）：", "自定义预设 " + (customCount + 1));
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name.Trim();

            FilterParams saved = _current.Clone(name, false);
            saved.Description = "自定义预设（修改参数自动保存）";
            int existing = _presets.FindIndex(p => !p.IsBuiltIn && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0) _presets[existing] = saved;
            else _presets.Add(saved);

            _current = saved.Clone(saved.Name, false);
            _settings.LastPresetName = _current.Name;
            _settings.Save();

            PresetManager.SaveCustomPresets(_presetFilePath, _presets);
            LoadPresetList();
            RefreshBindingPresetDropdown();
            SyncControlsFromParams();
            ShowToast("已创建并保存 · " + name, LiquidTheme.SkyBlue);
        }

        private void BtnDelPreset_Click(object sender, EventArgs e)
        {
            int idx = _presetList.SelectedIndex;
            if (idx < 0 || idx >= _presets.Count) return;
            if (_presets[idx].IsBuiltIn) return;
            _presets.RemoveAt(idx);
            PresetManager.SaveCustomPresets(_presetFilePath, _presets);
            LoadPresetList();
            RefreshBindingPresetDropdown();
        }

        private string PromptForName(string title, string prompt, string defaultVal)
        {
            using (Form dlg = new Form())
            {
                dlg.FormBorderStyle = FormBorderStyle.None;
                dlg.Size = new Size(416, 224);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ShowInTaskbar = false;
                dlg.BackColor = LiquidTheme.BgCard;
                dlg.ForeColor = LiquidTheme.TextDark;
                dlg.Font = FontManager.Body;
                dlg.KeyPreview = true;

                dlg.HandleCreated += (s, e) =>
                {
                    try
                    {
                        int pref = 2;
                        DwmSetWindowAttribute(dlg.Handle, 33, ref pref, sizeof(int));
                        int useDark = LiquidTheme.IsDark ? 1 : 0;
                        DwmSetWindowAttribute(dlg.Handle, 20, ref useDark, sizeof(int));
                    }
                    catch { }
                };

                dlg.Paint += (s, e) =>
                {
                    Graphics g = e.Graphics;
                    g.SmoothingMode = SmoothingMode.AntiAlias;

                    using (Pen border = new Pen(LiquidTheme.BorderHairline, 1.5f))
                        g.DrawRectangle(border, 0, 0, dlg.Width - 1, dlg.Height - 1);

                    // Rounded flat pill container around TextBox
                    using (GraphicsPath inp = LiquidTheme.RoundedRect(26, 94, 364, 42, 13f))
                    {
                        using (SolidBrush ib = new SolidBrush(LiquidTheme.BgSurface))
                            g.FillPath(ib, inp);
                        using (Pen ip = new Pen(LiquidTheme.BorderHairline, 1f))
                            g.DrawPath(ip, inp);
                    }
                };

                MouseEventHandler dragDlg = (s, e) =>
                {
                    if (e.Button == MouseButtons.Left)
                    {
                        ReleaseCapture();
                        SendMessage(dlg.Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
                    }
                };
                dlg.MouseDown += dragDlg;

                SmoothLabel lblTitle = new SmoothLabel();
                lblTitle.Text = title;
                lblTitle.Font = FontManager.SectionTitle;
                lblTitle.ForeColor = LiquidTheme.TextDark;
                lblTitle.BackColor = LiquidTheme.BgCard;
                lblTitle.Location = new Point(28, 24);
                lblTitle.AutoSize = true;
                lblTitle.MouseDown += dragDlg;
                dlg.Controls.Add(lblTitle);

                SmoothLabel lblSub = new SmoothLabel();
                lblSub.Text = prompt;
                lblSub.Font = FontManager.Caption;
                lblSub.ForeColor = LiquidTheme.TextSecondary;
                lblSub.BackColor = LiquidTheme.BgCard;
                lblSub.Location = new Point(28, 56);
                lblSub.AutoSize = true;
                lblSub.MouseDown += dragDlg;
                dlg.Controls.Add(lblSub);

                WindowControlButton btnX = new WindowControlButton(true);
                btnX.Location = new Point(362, 20);
                btnX.Click += (s, e) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
                dlg.Controls.Add(btnX);

                TextBox txt = new TextBox();
                txt.Text = defaultVal;
                txt.Font = FontManager.Body;
                txt.BackColor = LiquidTheme.BgSurface;
                txt.ForeColor = LiquidTheme.TextDark;
                txt.BorderStyle = BorderStyle.None;
                txt.Location = new Point(40, 106);
                txt.Width = 336;
                dlg.Controls.Add(txt);

                LiquidButton btnOk = new LiquidButton();
                btnOk.Text = "保存";
                btnOk.IsPrimary = true;
                btnOk.CornerRadius = 19f;
                btnOk.Size = new Size(176, 38);
                btnOk.Location = new Point(26, 158);
                btnOk.Click += (s, e) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                dlg.Controls.Add(btnOk);

                LiquidButton btnCancel = new LiquidButton();
                btnCancel.Text = "取消";
                btnCancel.IsPrimary = false;
                btnCancel.CornerRadius = 19f;
                btnCancel.Size = new Size(176, 38);
                btnCancel.Location = new Point(214, 158);
                btnCancel.Click += (s, e) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };
                dlg.Controls.Add(btnCancel);

                dlg.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; dlg.DialogResult = DialogResult.OK; dlg.Close(); }
                    else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; dlg.DialogResult = DialogResult.Cancel; dlg.Close(); }
                };

                dlg.Shown += (s, e) => { txt.Focus(); txt.SelectAll(); };

                return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text : null;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Clicking X hides to the bottom-right system tray (filter stays active with 0 FPS loss);
            // Right-clicking tray icon -> "退出" (or Windows shutdown) exits completely and restores colors.
            if (!_realExit && e.CloseReason == CloseReason.UserClosing)
            {
                FlushCustomPresetAutoSave();
                e.Cancel = true;
                if (_vsyncDriver != null) _vsyncDriver.Pause();
                this.Hide();
                return;
            }

            FlushCustomPresetAutoSave();
            LiquidTheme.WakeVSync = null;
            _colorTimer.Dispose();
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            if (_autoSaveTimer != null) { _autoSaveTimer.Stop(); _autoSaveTimer.Dispose(); _autoSaveTimer = null; }
            if (_vsyncDriver != null) { _vsyncDriver.Dispose(); _vsyncDriver = null; }
            if (_gameWatchTimer != null) { _gameWatchTimer.Stop(); _gameWatchTimer.Dispose(); _gameWatchTimer = null; }
            UnregisterGlobalHotkeys();
            if (_osdToast != null) { try { _osdToast.Close(); _osdToast.Dispose(); } catch { } _osdToast = null; }
            if (_crosshairForm != null) { try { _crosshairForm.Close(); _crosshairForm.Dispose(); } catch { } _crosshairForm = null; }
            if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); _trayIcon = null; }
            if (_engine != null) { _engine.Dispose(); _engine = null; }
            if (_avatarImg != null) { _avatarImg.Dispose(); _avatarImg = null; }
            if (_logoDarkImg != null) { _logoDarkImg.Dispose(); _logoDarkImg = null; }
            if (_logoLightImg != null) { _logoLightImg.Dispose(); _logoLightImg = null; }
            if (_logoCutoutImg != null) { _logoCutoutImg.Dispose(); _logoCutoutImg = null; }
            base.OnFormClosing(e);
        }
    }
}
