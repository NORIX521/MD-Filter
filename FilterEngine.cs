using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace GameFilterStudio
{
    /// <summary>
    /// Zero-FPS-Loss, Zero-Injection Windows Hardware Display Filter Engine:
    /// 1. NVIDIA NVAPI Hardware Digital Vibrance (NvAPI_SetDVCLevel) - runs in GPU display scanout (0 FPS loss)
    /// 2. Per-Channel 3x256 Hardware Gamma LUT (SetDeviceGammaRamp) - runs in monitor CRTC DAC/LUT (0 FPS loss)
    /// Completely avoids Magnification.dll / DWM composition so Windows DirectFlip / MPO stays 100% active!
    /// </summary>
    public class FilterEngine : IDisposable
    {
        // --- GDI Hardware 3x256 Gamma LUT ---
        [StructLayout(LayoutKind.Sequential)]
        private struct RAMP
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Red;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Green;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Blue;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetDeviceGammaRamp(IntPtr hDC, ref RAMP lpRamp);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetDeviceGammaRamp(IntPtr hDC, ref RAMP lpRamp);

        // --- NVIDIA NVAPI Hardware Digital Vibrance (Zero FPS Loss) ---
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr NvQueryInterface(uint id);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvAPI_Initialize_t();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvAPI_Unload_t();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvAPI_EnumNvidiaDisplayHandle_t(uint thisEnum, out IntPtr pNvDispHandle);

        [StructLayout(LayoutKind.Sequential)]
        private struct NV_DISPLAY_DVC_INFO
        {
            public uint version;
            public int currentLevel;
            public int minLevel;
            public int maxLevel;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvAPI_GetDVCInfo_t(IntPtr hNvDisplay, uint outputId, ref NV_DISPLAY_DVC_INFO pDVCInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvAPI_SetDVCLevel_t(IntPtr hNvDisplay, uint outputId, int level);

        private class NvDisplayEntry
        {
            public IntPtr Handle;
            public int OriginalLevel;
            public int MinLevel;
            public int MaxLevel;
            public int LastSetLevel;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("kernel32.dll")]
        private static extern bool FreeLibrary(IntPtr hModule);

        // --- AMD ADL Hardware Saturation (Zero FPS Loss on AMD GPUs) ---
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ADL_MAIN_MALLOC_CALLBACK(int iSize);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ADL_Main_Control_Create_t(ADL_MAIN_MALLOC_CALLBACK callback, int iEnumConnectedAdapters);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ADL_Main_Control_Destroy_t();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ADL_Adapter_NumberOfAdapters_Get_t(ref int lpNumAdapters);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ADL_Display_Color_Set_t(int iAdapterIndex, int iDisplayIndex, int iColorType, int iValue);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int ADL_Display_Color_Get_t(int iAdapterIndex, int iDisplayIndex, int iColorType,
            ref int lpCurrent, ref int lpDefault, ref int lpMin, ref int lpMax, ref int lpStep);

        private const int ADL_DISPLAY_COLOR_SATURATION = 8;
        private IntPtr _amdLib = IntPtr.Zero;
        private bool _amdReady = false;
        private ADL_MAIN_MALLOC_CALLBACK _amdMallocDelegate;
        private ADL_Main_Control_Destroy_t _amdDestroy;
        private ADL_Display_Color_Set_t _amdSetColor;
        private int _amdAdapterCount = 0;
        private int _amdDefaultSat = 100;
        private int _amdMinSat = 0;
        private int _amdMaxSat = 200;
        private int _amdLastSat = 100;

        private bool _nvReady;
        private NvAPI_Unload_t _nvUnload;
        private NvAPI_SetDVCLevel_t _nvSetDvc;
        private List<NvDisplayEntry> _nvDisplays = new List<NvDisplayEntry>();

        private volatile bool _gammaReady;
        public volatile bool AdvancedColor;

        [DllImport("user32.dll")]
        static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")]
        static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] byte[] pathData,
            ref uint modes, [Out] byte[] modeData, IntPtr topology);
        [DllImport("user32.dll")]
        static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] data);

        // DISPLAYCONFIG_PATH_INFO is 72 bytes. Target adapter LUID and id start at byte 20.
        public static bool AdvancedColorEnabled()
        {
            try
            {
                uint n, m;
                if (GetDisplayConfigBufferSizes(2, out n, out m) != 0) return false;
                byte[] paths = new byte[n * 72];
                if (QueryDisplayConfig(2, ref n, paths, ref m, new byte[m * 64], IntPtr.Zero) != 0) return false;
                for (int i = 0; i < n; ++i)
                {
                    byte[] info = new byte[32];
                    info[0] = 9; // DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO
                    info[4] = 32;
                    Buffer.BlockCopy(paths, i * 72 + 20, info, 8, 12);
                    if (DisplayConfigGetDeviceInfo(info) == 0 && (info[20] & 2) != 0) return true;
                }
            }
            catch (EntryPointNotFoundException) { }
            return false;
        }
        private bool _hasOriginalRamp;
        private RAMP _originalRamp;
        private volatile bool _disposed;

        // Coalescing zero-idle-CPU background worker
        private readonly object _sync = new object();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);
        private readonly Thread _worker;
        private FilterParams _pendingParams;
        private bool _pendingEnabled;
        private bool _dirtyDvc;
        private bool _dirtyGamma;
        private bool _hasWork;
        private long _lastGammaTicks;

        public bool IsNvDvcReady { get { return _nvReady; } }
        public bool IsAmdAdlReady { get { return _amdReady; } }
        public bool IsHardwareVibranceReady { get { return _nvReady || _amdReady; } }
        public string GpuVibranceVendor { get { return _nvReady ? "NVIDIA" : (_amdReady ? "AMD" : ""); } }
        public bool IsGammaReady { get { return _gammaReady; } }

        public FilterEngine()
        {
            InitializeNvApi();
            if (!_nvReady) InitializeAmdAdl();
            CaptureOriginalGammaRamp();

            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.Name = "HardwareFilterWorker";
            _worker.Priority = ThreadPriority.AboveNormal;
            _worker.Start();
        }

        private void InitializeNvApi()
        {
            try
            {
                IntPtr pInit = NvQueryInterface(0x0150E828);
                IntPtr pUnload = NvQueryInterface(0xD22BDD7E);
                IntPtr pEnum = NvQueryInterface(0x9ABDD40D);
                IntPtr pGetDvc = NvQueryInterface(0x4085DE45);
                IntPtr pSetDvc = NvQueryInterface(0x172409B4);

                if (pInit == IntPtr.Zero || pEnum == IntPtr.Zero || pGetDvc == IntPtr.Zero || pSetDvc == IntPtr.Zero)
                    return;

                NvAPI_Initialize_t init = (NvAPI_Initialize_t)Marshal.GetDelegateForFunctionPointer(pInit, typeof(NvAPI_Initialize_t));
                if (init() != 0) return;

                if (pUnload != IntPtr.Zero)
                    _nvUnload = (NvAPI_Unload_t)Marshal.GetDelegateForFunctionPointer(pUnload, typeof(NvAPI_Unload_t));

                NvAPI_EnumNvidiaDisplayHandle_t enumDisp = (NvAPI_EnumNvidiaDisplayHandle_t)Marshal.GetDelegateForFunctionPointer(pEnum, typeof(NvAPI_EnumNvidiaDisplayHandle_t));
                NvAPI_GetDVCInfo_t getDvc = (NvAPI_GetDVCInfo_t)Marshal.GetDelegateForFunctionPointer(pGetDvc, typeof(NvAPI_GetDVCInfo_t));
                _nvSetDvc = (NvAPI_SetDVCLevel_t)Marshal.GetDelegateForFunctionPointer(pSetDvc, typeof(NvAPI_SetDVCLevel_t));

                uint i = 0;
                IntPtr hDisp;
                while (enumDisp(i, out hDisp) == 0)
                {
                    NV_DISPLAY_DVC_INFO info = new NV_DISPLAY_DVC_INFO();
                    info.version = (uint)(Marshal.SizeOf(typeof(NV_DISPLAY_DVC_INFO)) | (1 << 16));
                    if (getDvc(hDisp, 0, ref info) == 0 && info.maxLevel > info.minLevel)
                    {
                        NvDisplayEntry entry = new NvDisplayEntry();
                        entry.Handle = hDisp;
                        // Always use true neutral 0 (minLevel) as factory default so closing always restores clean DVC=0
                        entry.OriginalLevel = info.minLevel;
                        entry.MinLevel = info.minLevel;
                        entry.MaxLevel = info.maxLevel;
                        entry.LastSetLevel = info.currentLevel;
                        _nvDisplays.Add(entry);
                    }
                    i++;
                }

                _nvReady = (_nvDisplays.Count > 0);
            }
            catch
            {
                _nvReady = false;
            }
        }

        private void InitializeAmdAdl()
        {
            try
            {
                _amdLib = LoadLibrary("atiadlxx.dll");
                if (_amdLib == IntPtr.Zero) return;

                IntPtr pCreate = GetProcAddress(_amdLib, "ADL_Main_Control_Create");
                IntPtr pDestroy = GetProcAddress(_amdLib, "ADL_Main_Control_Destroy");
                IntPtr pNum = GetProcAddress(_amdLib, "ADL_Adapter_NumberOfAdapters_Get");
                IntPtr pGet = GetProcAddress(_amdLib, "ADL_Display_Color_Get");
                IntPtr pSet = GetProcAddress(_amdLib, "ADL_Display_Color_Set");

                if (pCreate == IntPtr.Zero || pNum == IntPtr.Zero || pGet == IntPtr.Zero || pSet == IntPtr.Zero)
                    return;

                _amdMallocDelegate = new ADL_MAIN_MALLOC_CALLBACK(size => Marshal.AllocHGlobal(size));
                ADL_Main_Control_Create_t create = (ADL_Main_Control_Create_t)Marshal.GetDelegateForFunctionPointer(pCreate, typeof(ADL_Main_Control_Create_t));
                if (create(_amdMallocDelegate, 1) != 0) return;

                if (pDestroy != IntPtr.Zero)
                    _amdDestroy = (ADL_Main_Control_Destroy_t)Marshal.GetDelegateForFunctionPointer(pDestroy, typeof(ADL_Main_Control_Destroy_t));

                ADL_Adapter_NumberOfAdapters_Get_t getNum = (ADL_Adapter_NumberOfAdapters_Get_t)Marshal.GetDelegateForFunctionPointer(pNum, typeof(ADL_Adapter_NumberOfAdapters_Get_t));
                ADL_Display_Color_Get_t getColor = (ADL_Display_Color_Get_t)Marshal.GetDelegateForFunctionPointer(pGet, typeof(ADL_Display_Color_Get_t));
                _amdSetColor = (ADL_Display_Color_Set_t)Marshal.GetDelegateForFunctionPointer(pSet, typeof(ADL_Display_Color_Set_t));

                int count = 0;
                if (getNum(ref count) == 0 && count > 0)
                {
                    _amdAdapterCount = count;
                    for (int a = 0; a < Math.Min(count, 8); a++)
                    {
                        int cur = 100, def = 100, mn = 0, mx = 200, step = 1;
                        if (getColor(a, 0, ADL_DISPLAY_COLOR_SATURATION, ref cur, ref def, ref mn, ref mx, ref step) == 0 && mx > mn)
                        {
                            _amdDefaultSat = def;
                            _amdMinSat = mn;
                            _amdMaxSat = mx;
                            _amdLastSat = cur;
                            _amdReady = true;
                            break;
                        }
                    }
                }
            }
            catch
            {
                _amdReady = false;
            }
        }

        private void CaptureOriginalGammaRamp()
        {
            // Always construct Windows standard linear 1.0 identity ramp (0..65535) as guaranteed clean restore baseline,
            // so even if a previous instance was force-killed while a filter was active, closing the app ALWAYS restores true normal colors!
            _originalRamp = CreateLinearIdentityRamp();
            _hasOriginalRamp = true;

            IntPtr hdc = IntPtr.Zero;
            try
            {
                hdc = GetDC(IntPtr.Zero);
                if (hdc != IntPtr.Zero)
                {
                    RAMP cur = new RAMP();
                    cur.Red = new ushort[256];
                    cur.Green = new ushort[256];
                    cur.Blue = new ushort[256];
                    _gammaReady = GetDeviceGammaRamp(hdc, ref cur);
                }
            }
            catch
            {
                _gammaReady = false;
            }
            finally
            {
                if (hdc != IntPtr.Zero)
                    ReleaseDC(IntPtr.Zero, hdc);
            }
        }

        private static RAMP CreateLinearIdentityRamp()
        {
            RAMP r = new RAMP();
            r.Red = new ushort[256];
            r.Green = new ushort[256];
            r.Blue = new ushort[256];
            for (int i = 0; i < 256; i++)
            {
                ushort v = (ushort)(i * 257); // Exact 0..65535 linear identity
                r.Red[i] = v;
                r.Green[i] = v;
                r.Blue[i] = v;
            }
            return r;
        }

        public void ApplyAsync(FilterParams p, bool enabled, bool dvcChanged, bool gammaChanged)
        {
            if (_disposed) return;

            FilterParams snapshot = (p != null) ? p.Clone(p.Name, p.IsBuiltIn) : null;
            lock (_sync)
            {
                _pendingParams = snapshot;
                _pendingEnabled = enabled;
                if (dvcChanged) _dirtyDvc = true;
                if (gammaChanged) _dirtyGamma = true;
                _hasWork = true;
            }
            _signal.Set();
        }

        public void Apply(FilterParams p, bool enabled)
        {
            ApplyAsync(p, enabled, true, true);
        }

        public void Reset()
        {
            ApplyAsync(null, false, true, true);
        }

        private void WorkerLoop()
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (!_disposed)
            {
                // Completely asleep (0.0% CPU) until a parameter actually changes
                _signal.WaitOne(Timeout.Infinite);
                if (_disposed) break;

                Thread.Sleep(12);

                FilterParams snap = null;
                bool enabled = false;
                bool doDvc = false;
                bool doGamma = false;

                lock (_sync)
                {
                    if (!_hasWork) continue;
                    snap = _pendingParams;
                    enabled = _pendingEnabled;
                    doDvc = _dirtyDvc;
                    doGamma = _dirtyGamma;
                    _dirtyDvc = false;

                    long nowMs = sw.ElapsedMilliseconds;
                    if (doGamma && (nowMs - _lastGammaTicks) < 50)
                    {
                        doGamma = false;
                    }
                    else
                    {
                        _dirtyGamma = false;
                    }

                    if (!_dirtyDvc && !_dirtyGamma)
                        _hasWork = false;
                }

                if (_disposed) break;

                if (!enabled || snap == null || snap.IsIdentity())
                {
                    ResetImmediate(doDvc || !enabled, doGamma || !enabled);
                    if (doGamma || !enabled) _lastGammaTicks = sw.ElapsedMilliseconds;
                }
                else
                {
                    if (doDvc && (_nvReady || _amdReady))
                    {
                        if (_nvReady) ApplyNvDvcImmediate(snap.Saturation);
                        else if (_amdReady) ApplyAmdSatImmediate(snap.Saturation);
                    }
                    if (doGamma && !AdvancedColor)
                    {
                        if (!_gammaReady) CaptureOriginalGammaRamp();
                        if (_gammaReady) ApplyGammaLutImmediate(snap);
                        _lastGammaTicks = sw.ElapsedMilliseconds;
                    }
                }

                bool stillDirty;
                lock (_sync) { stillDirty = _dirtyGamma || _dirtyDvc; }
                if (stillDirty && !_disposed)
                {
                    Thread.Sleep(45);
                    _signal.Set();
                }
            }

            ResetImmediate(true, true);
        }

        private void ApplyNvDvcImmediate(double saturation)
        {
            if (!_nvReady || _nvSetDvc == null) return;
            foreach (NvDisplayEntry d in _nvDisplays)
            {
                int target;
                if (saturation >= 1.0)
                {
                    // Map 1.0..2.2 -> OriginalLevel..MaxLevel (e.g., 0..63)
                    double t = Math.Min(1.0, (saturation - 1.0) / 1.2);
                    target = d.OriginalLevel + (int)Math.Round(t * (d.MaxLevel - d.OriginalLevel));
                }
                else
                {
                    // Map 0.0..1.0 -> MinLevel..OriginalLevel
                    double t = Math.Max(0.0, saturation);
                    target = d.MinLevel + (int)Math.Round(t * (d.OriginalLevel - d.MinLevel));
                }

                if (target < d.MinLevel) target = d.MinLevel;
                if (target > d.MaxLevel) target = d.MaxLevel;

                if (target != d.LastSetLevel)
                {
                    try
                    {
                        if (_nvSetDvc(d.Handle, 0, target) == 0)
                            d.LastSetLevel = target;
                    }
                    catch { }
                }
            }
        }

        private void ApplyAmdSatImmediate(double saturation)
        {
            if (!_amdReady || _amdSetColor == null) return;
            int target;
            if (saturation >= 1.0)
                target = _amdDefaultSat + (int)Math.Round(Math.Min(1.0, (saturation - 1.0) / 1.2) * (_amdMaxSat - _amdDefaultSat));
            else
                target = _amdMinSat + (int)Math.Round(Math.Max(0.0, saturation) * (_amdDefaultSat - _amdMinSat));

            if (target < _amdMinSat) target = _amdMinSat;
            if (target > _amdMaxSat) target = _amdMaxSat;
            if (target == _amdLastSat) return;

            for (int a = 0; a < Math.Min(_amdAdapterCount, 8); a++)
            {
                try { _amdSetColor(a, 0, ADL_DISPLAY_COLOR_SATURATION, target); } catch { }
            }
            _amdLastSat = target;
        }

        private void ResetImmediate(bool resetDvc, bool resetGamma)
        {
            if (resetDvc && _nvReady && _nvSetDvc != null)
            {
                foreach (NvDisplayEntry d in _nvDisplays)
                {
                    try
                    {
                        _nvSetDvc(d.Handle, 0, d.OriginalLevel);
                        d.LastSetLevel = d.OriginalLevel;
                    }
                    catch { }
                }
            }
            if (resetDvc && _amdReady && _amdSetColor != null)
            {
                for (int a = 0; a < Math.Min(_amdAdapterCount, 8); a++)
                {
                    try { _amdSetColor(a, 0, ADL_DISPLAY_COLOR_SATURATION, _amdDefaultSat); } catch { }
                }
                _amdLastSat = _amdDefaultSat;
            }

            if (resetGamma && !AdvancedColor && _hasOriginalRamp)
            {
                IntPtr hdc = IntPtr.Zero;
                try
                {
                    hdc = GetDC(IntPtr.Zero);
                    if (hdc != IntPtr.Zero)
                    {
                        RAMP copy = CloneRamp(_originalRamp);
                        SetDeviceGammaRamp(hdc, ref copy);
                    }
                }
                catch { }
                finally
                {
                    if (hdc != IntPtr.Zero)
                        ReleaseDC(IntPtr.Zero, hdc);
                }
            }
        }

        /// <summary>
        /// Camera-RAW Style Decoupled Parametric Tone Curve (256-entry 16-bit Hardware LUT).
        /// Decouples Shadows, Midtone Dehaze/Contrast, and Highlights so:
        /// - Pulling down Highlights removes bright mist/snow glare WITHOUT turning highlights muddy gray (preserves highlight slope!)
        /// - Raising Contrast sharpens midtone clarity WITHOUT pushing highlights back into clipping or crushing darks!
        /// </summary>
        public static double EvaluateToneCurve(double x, FilterParams p)
        {
            if (p == null) return x;

            // 1. Levels (Black / White point remap)
            double bp = Math.Max(0.0, Math.Min(0.25, p.BlackLevel));
            double wp = Math.Max(bp + 0.1, Math.Min(1.0, p.WhiteLevel));
            double v = Clamp01((x - bp) / (wp - bp));

            // 2. Decoupled RAW Shadow Lift (strictly localized to 0.00..0.42; zero impact on brights)
            if (Math.Abs(p.ShadowLift) > 0.001)
            {
                double toe = Math.Pow(1.0 - v, 3.0) * Math.Pow(v + 0.003, 0.50);
                v = Clamp01(v + p.ShadowLift * toe * 0.92);
            }

            // 3. Gamma (midtone exposure pivot)
            double gamma = Math.Max(0.4, Math.Min(2.5, p.Gamma));
            if (Math.Abs(gamma - 1.0) > 0.001)
            {
                v = Math.Pow(v, 1.0 / gamma);
            }

            // 4. Non-Clipping Filmic Midtone Contrast (steep midtones, protected shadow toe & highlight shoulder)
            double cPow = Math.Max(0.4, Math.Min(2.2, p.Contrast));
            if (Math.Abs(cPow - 1.0) > 0.001)
            {
                double pivot = 0.46;
                double curved;
                if (v < pivot)
                {
                    double t = v / pivot;
                    double toeGuard = 0.25 + 0.75 * Math.Pow(t, 0.55);
                    double effPow = 1.0 + (cPow - 1.0) * toeGuard;
                    curved = pivot * Math.Pow(t, effPow);
                }
                else
                {
                    double t = (1.0 - v) / (1.0 - pivot);
                    double shGuard = 0.45 + 0.55 * Math.Pow(t, 0.45);
                    double effPow = 1.0 + (cPow - 1.0) * shGuard;
                    curved = 1.0 - (1.0 - pivot) * Math.Pow(t, effPow);
                }
                v = Clamp01(curved);
            }

            // 5. Extra S-Curve micro-clarity
            if (p.SCurve > 0.001)
            {
                double s = v * v * (3.0 - 2.0 * v);
                v = Clamp01(v + (s - v) * p.SCurve * 0.50);
            }

            // 6. Camera-RAW Post-Contrast Highlight Recovery & Bright-Mist Dehaze
            // Runs AFTER Contrast so Contrast never re-blows highlights!
            // Uses a bell-shaped pull centered around 0.62..0.92 + gentle endpoint taper,
            // keeping the 0.78..1.00 highlight slope crisp (zero flat/gray JPEG look!).
            if (p.HighlightRoll > 0.001)
            {
                // Component A: True Camera-RAW bell-shaped recovery peaking at v=0.71 (pulls down bright fog/snow glare)
                // and returning to 0 at v=1.0 so specular whites stay crisp and highlight slope stays > 1.0 (zero muddy gray!).
                double bell = Math.Pow(v, 2.2) * Math.Pow(1.0 - v, 0.90) * 3.8;
                // Component B: Very gentle specular ceiling control (keeps 1.00 crisp around 0.95..0.97)
                double ceilPull = Math.Pow(v, 5.0) * 0.045;
                v = Clamp01(v - p.HighlightRoll * (bell * 0.24 + ceilPull));
            }
            else if (p.HighlightRoll < -0.001)
            {
                double hiBoost = Math.Pow(v, 2.0) * (1.0 - 0.3 * v);
                v = Clamp01(v - p.HighlightRoll * hiBoost * 0.25);
            }

            // 7. Soft-Tapered Brightness
            if (Math.Abs(p.Brightness) > 0.001)
            {
                double bWeight = 0.30 + 0.70 * (4.0 * v * (1.0 - v));
                v = Clamp01(v + p.Brightness * bWeight);
            }

            return Clamp01(v);
        }

        private static void GetChannelMultipliers(FilterParams p, out double rMul, out double gMul, out double bMul)
        {
            double temp = p.Temperature;
            double tint = p.Tint;

            rMul = ClampDouble((1.0 + temp * 0.16 + tint * 0.08) * p.RedGain, 0.35, 1.45);
            gMul = ClampDouble((1.0 - tint * 0.10) * p.GreenGain, 0.35, 1.45);
            bMul = ClampDouble((1.0 - temp * 0.20 + tint * 0.08) * p.BlueGain, 0.35, 1.45);

            if (p.Style == FilterStyleMode.Cinema)
            {
                rMul *= 1.03;
                bMul *= 1.02;
            }
            else if (p.Style == FilterStyleMode.NightVision)
            {
                rMul *= 0.48;
                gMul *= 1.08;
                bMul *= 0.48;
            }
            else if (p.Style == FilterStyleMode.WarmEyeCare)
            {
                rMul *= 1.02;
                gMul *= 0.96;
                bMul *= 0.82;
            }
        }

        private void ApplyGammaLutImmediate(FilterParams p)
        {
            IntPtr hdc = IntPtr.Zero;
            try
            {
                hdc = GetDC(IntPtr.Zero);
                if (hdc == IntPtr.Zero) return;

                double rMul, gMul, bMul;
                GetChannelMultipliers(p, out rMul, out gMul, out bMul);

                RAMP ramp = new RAMP();
                ramp.Red = new ushort[256];
                ramp.Green = new ushort[256];
                ramp.Blue = new ushort[256];

                for (int i = 0; i < 256; i++)
                {
                    double x = i / 255.0;
                    double baseY = EvaluateToneCurve(x, p);

                    double ry = Clamp01(baseY * rMul);
                    double gy = Clamp01(baseY * gMul);
                    double by = Clamp01(baseY * bMul);

                    // Subtle Cinema Teal-Shadow / Warm-Highlight split in hardware LUT
                    if (p.Style == FilterStyleMode.Cinema)
                    {
                        double hi = baseY * baseY;
                        double lo = (1.0 - baseY) * (1.0 - baseY);
                        ry = Clamp01(ry + 0.025 * hi - 0.015 * lo);
                        by = Clamp01(by - 0.020 * hi + 0.020 * lo);
                    }

                    ramp.Red[i] = ToUShort16(ry);
                    ramp.Green[i] = ToUShort16(gy);
                    ramp.Blue[i] = ToUShort16(by);
                }

                bool ok = SetDeviceGammaRamp(hdc, ref ramp);
                if (!ok)
                {
                    _gammaReady = false;
                }
            }
            catch
            {
                _gammaReady = false;
            }
            finally
            {
                if (hdc != IntPtr.Zero)
                    ReleaseDC(IntPtr.Zero, hdc);
            }
        }

        /// <summary>
        /// Used for UI color spectrum preview and 3D LUT (.cube) export.
        /// </summary>
        public static float[,] BuildColorMatrix(FilterParams p)
        {
            float[,] m = Identity5x5();

            float s = (float)p.Saturation;
            if (Math.Abs(s - 1.0f) > 0.001f)
            {
                float rw = 0.2126f, gw = 0.7152f, bw = 0.0722f;
                float inv = 1.0f - s;
                float[,] sat = Identity5x5();
                sat[0, 0] = rw * inv + s; sat[0, 1] = rw * inv;     sat[0, 2] = rw * inv;
                sat[1, 0] = gw * inv;     sat[1, 1] = gw * inv + s; sat[1, 2] = gw * inv;
                sat[2, 0] = bw * inv;     sat[2, 1] = bw * inv;     sat[2, 2] = bw * inv + s;
                m = Multiply5x5(m, sat);
            }

            double rMul, gMul, bMul;
            GetChannelMultipliers(p, out rMul, out gMul, out bMul);
            float[,] wb = Identity5x5();
            wb[0, 0] = (float)rMul;
            wb[1, 1] = (float)gMul;
            wb[2, 2] = (float)bMul;
            m = Multiply5x5(m, wb);

            return m;
        }

        private static ushort ToUShort16(double y)
        {
            int val = (int)Math.Round(y * 65535.0);
            if (val < 0) val = 0;
            if (val > 65535) val = 65535;
            return (ushort)val;
        }

        private static float[,] Identity5x5()
        {
            float[,] m = new float[5, 5];
            for (int i = 0; i < 5; i++) m[i, i] = 1.0f;
            return m;
        }

        private static float[,] Multiply5x5(float[,] a, float[,] b)
        {
            float[,] r = new float[5, 5];
            for (int i = 0; i < 5; i++)
                for (int j = 0; j < 5; j++)
                {
                    float sum = 0.0f;
                    for (int k = 0; k < 5; k++) sum += a[i, k] * b[k, j];
                    r[i, j] = sum;
                }
            return r;
        }

        private static RAMP CloneRamp(RAMP src)
        {
            RAMP dst = new RAMP();
            dst.Red = (ushort[])src.Red.Clone();
            dst.Green = (ushort[])src.Green.Clone();
            dst.Blue = (ushort[])src.Blue.Clone();
            return dst;
        }

        private static double Clamp01(double v)
        {
            if (v < 0.0) return 0.0;
            if (v > 1.0) return 1.0;
            return v;
        }

        private static double ClampDouble(double v, double min, double max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _signal.Set();
            try { _worker.Join(800); } catch { }

            // Final synchronous safety restoration BEFORE unloading GPU libraries
            ResetImmediate(true, true);

            _nvReady = false;
            _nvSetDvc = null;
            if (_nvUnload != null)
            {
                try { _nvUnload(); } catch { }
                _nvUnload = null;
            }

            _amdReady = false;
            _amdSetColor = null;
            if (_amdDestroy != null)
            {
                try { _amdDestroy(); } catch { }
                _amdDestroy = null;
            }
            if (_amdLib != IntPtr.Zero)
            {
                try { FreeLibrary(_amdLib); } catch { }
                _amdLib = IntPtr.Zero;
            }
            try { _signal.Close(); } catch { }
        }
    }
}
