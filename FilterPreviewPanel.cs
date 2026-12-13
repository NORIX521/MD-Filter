using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GameFilterStudio
{
    /// <summary>
    /// Fast (<1ms) Windows Registry hardware detector for CPU & primary discrete GPU names.
    /// </summary>
    public static class HardwareSpecHelper
    {
        public static string GetCpuName()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("ProcessorNameString");
                        if (v != null)
                        {
                            string s = v.ToString().Trim();
                            while (s.Contains("  ")) s = s.Replace("  ", " ");
                            return s;
                        }
                    }
                }
            }
            catch { }
            return "Desktop Processor";
        }

        public static string GetGpuName()
        {
            string fallback = "Hardware Display Adapter";
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls != null)
                    {
                        foreach (string sub in cls.GetSubKeyNames())
                        {
                            if (sub.Length != 4) continue;
                            try
                            {
                                using (RegistryKey sk = cls.OpenSubKey(sub))
                                {
                                    if (sk == null) continue;
                                    object desc = sk.GetValue("DriverDesc");
                                    if (desc == null) continue;
                                    string name = desc.ToString().Trim();
                                    if (string.IsNullOrEmpty(name)) continue;
                                    if (name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        name.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        name.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        return name;
                                    }
                                    fallback = name;
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            return fallback;
        }
    }

    /// <summary>
    /// Interactive Real-Time Before / After Split-Screen Filter Showcase (Zero-Flicker Double-Buffered).
    /// Applies the exact FilterEngine tone curve & color matrix to the right side of the preview in real time,
    /// with a liquid-glass tactile drag handle and 4 built-in game lighting scenes + live screen capture!
    /// </summary>
    public class FilterPreviewPanel : Control
    {
        private Bitmap _origBmp;
        private Bitmap _filtBmp;
        private int _sceneIndex = 0;
        private float _splitRatio = 0.50f;
        private Spring1D _splitSpring = new Spring1D(0.50f, 360f, 28f);
        private bool _dragging = false;
        private bool _hovered = false;

        public string ActivePresetName = "默认还原";
        public bool FilterEnabled = true;

        public FilterPreviewPanel()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);
            this.Cursor = Cursors.SizeWE;
            this.BackColor = LiquidTheme.BgCard;
            LoadBuiltInScene(0);
        }

        public int SceneIndex { get { return _sceneIndex; } }

        public bool StepAnimation(float dt)
        {
            if (_splitSpring.Step(dt))
            {
                _splitRatio = Math.Max(0.06f, Math.Min(0.94f, _splitSpring.Value));
                if (this.Visible) Invalidate();
                return true;
            }
            return false;
        }

        public void LoadBuiltInScene(int index)
        {
            _sceneIndex = index;
            if (_origBmp != null) { _origBmp.Dispose(); _origBmp = null; }
            if (index == 0)
            {
                Bitmap embedded = LoadEmbeddedSample();
                if (embedded != null) { _origBmp = embedded; return; }
            }
            _origBmp = RenderGameScene(index, 640, 360);
        }

        private static Bitmap LoadEmbeddedSample()
        {
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (System.IO.Stream st = asm.GetManifestResourceStream("GameFilterStudio.sample_game.jpg"))
                {
                    if (st != null)
                    {
                        using (Image img = Image.FromStream(st))
                        {
                            Bitmap bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                            using (Graphics g = Graphics.FromImage(bmp))
                                g.DrawImage(img, 0, 0, img.Width, img.Height);
                            return bmp;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static Rectangle ComputeCoverRect(int srcW, int srcH, int dstW, int dstH)
        {
            float srcAspect = (float)srcW / Math.Max(1, srcH);
            float dstAspect = (float)dstW / Math.Max(1, dstH);
            if (dstAspect > srcAspect)
            {
                int drawW = dstW;
                int drawH = (int)(dstW / srcAspect);
                return new Rectangle(0, (dstH - drawH) / 2, drawW, drawH);
            }
            else
            {
                int drawH = dstH;
                int drawW = (int)(dstH * srcAspect);
                return new Rectangle((dstW - drawW) / 2, 0, drawW, drawH);
            }
        }

        public void SetCustomCapture(Bitmap captured)
        {
            if (captured == null) return;
            _sceneIndex = -1;
            if (_origBmp != null) { _origBmp.Dispose(); _origBmp = null; }
            Bitmap resized = new Bitmap(960, 540, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(resized))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(captured, 0, 0, 960, 540);
            }
            _origBmp = resized;
        }

        public void UpdateFilteredPreview(FilterParams p, bool enabled, string presetName)
        {
            ActivePresetName = string.IsNullOrEmpty(presetName) ? "默认还原" : presetName;
            FilterEnabled = enabled;
            if (_origBmp == null) return;

            if (_filtBmp != null) { _filtBmp.Dispose(); _filtBmp = null; }

            if (!enabled || p == null || p.IsIdentity())
            {
                _filtBmp = (Bitmap)_origBmp.Clone();
                Invalidate();
                return;
            }

            // Build 256-entry tone curve LUT + 5x5 color matrix for fast <2ms pixel transform
            double[] lut = new double[256];
            for (int i = 0; i < 256; i++)
                lut[i] = FilterEngine.EvaluateToneCurve(i / 255.0, p);

            float[,] mat = FilterEngine.BuildColorMatrix(p);

            int w = _origBmp.Width;
            int h = _origBmp.Height;
            Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);

            BitmapData srcData = _origBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData dstData = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int bytes = Math.Abs(srcData.Stride) * h;
                byte[] buf = new byte[bytes];
                Marshal.Copy(srcData.Scan0, buf, 0, bytes);

                float m00 = mat[0, 0], m10 = mat[1, 0], m20 = mat[2, 0], m40 = mat[4, 0];
                float m01 = mat[0, 1], m11 = mat[1, 1], m21 = mat[2, 1], m41 = mat[4, 1];
                float m02 = mat[0, 2], m12 = mat[1, 2], m22 = mat[2, 2], m42 = mat[4, 2];

                for (int i = 0; i < bytes; i += 4)
                {
                    double b = lut[buf[i]];
                    double gr = lut[buf[i + 1]];
                    double r = lut[buf[i + 2]];

                    double nr = r * m00 + gr * m10 + b * m20 + m40;
                    double ng = r * m01 + gr * m11 + b * m21 + m41;
                    double nb = r * m02 + gr * m12 + b * m22 + m42;

                    int ir = (int)(nr * 255.0 + 0.5);
                    int ig = (int)(ng * 255.0 + 0.5);
                    int ib = (int)(nb * 255.0 + 0.5);

                    buf[i]     = (byte)(ib < 0 ? 0 : (ib > 255 ? 255 : ib));
                    buf[i + 1] = (byte)(ig < 0 ? 0 : (ig > 255 ? 255 : ig));
                    buf[i + 2] = (byte)(ir < 0 ? 0 : (ir > 255 ? 255 : ir));
                }

                Marshal.Copy(buf, 0, dstData.Scan0, bytes);
            }
            finally
            {
                _origBmp.UnlockBits(srcData);
                dst.UnlockBits(dstData);
            }

            _filtBmp = dst;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                this.Capture = true;
                UpdateSplitTarget(e.X);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) UpdateSplitTarget(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging) { _dragging = false; this.Capture = false; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hovered = false; Invalidate(); }

        private void UpdateSplitTarget(int mouseX)
        {
            float r = Math.Max(0.06f, Math.Min(0.94f, (float)mouseX / Math.Max(1, this.Width)));
            _splitSpring.Target = r;
            LiquidTheme.RequestFrame();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(LiquidTheme.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            int w = this.Width - 1;
            int h = this.Height - 1;
            if (w <= 20 || h <= 20) return;

            int splitX = (int)(w * _splitRatio);

            using (GraphicsPath clip = LiquidTheme.RoundedRect(0.5f, 0.5f, w - 1f, h - 1f, 12f))
            {
                g.SetClip(clip);

                // Left half: Original ("原画") with aspect-preserving cover crop
                if (_origBmp != null)
                {
                    Rectangle drawRect = ComputeCoverRect(_origBmp.Width, _origBmp.Height, this.Width, this.Height);
                    g.SetClip(new Rectangle(0, 0, splitX, this.Height), CombineMode.Intersect);
                    g.DrawImage(_origBmp, drawRect);
                }

                // Right half: Filtered ("滤镜") with identical cover crop
                g.SetClip(clip);
                if (_filtBmp != null)
                {
                    Rectangle drawRect = ComputeCoverRect(_filtBmp.Width, _filtBmp.Height, this.Width, this.Height);
                    g.SetClip(new Rectangle(splitX, 0, this.Width - splitX, this.Height), CombineMode.Intersect);
                    g.DrawImage(_filtBmp, drawRect);
                }

                g.SetClip(clip);

                // Subtle bottom readability scrim
                using (LinearGradientBrush scrim = new LinearGradientBrush(
                    new Rectangle(0, h - 46, this.Width, 48),
                    Color.FromArgb(0, 0, 0, 0), Color.FromArgb(145, 0, 0, 0), 90f))
                    g.FillRectangle(scrim, 0, h - 46, this.Width, 48);

                // Top-left & Top-right liquid-glass translucent badges
                DrawGlassBadge(g, 12, 12, "原画");
                string rightTag = FilterEnabled ? ("滤镜 · " + ActivePresetName) : "滤镜已暂停";
                SizeF rtSz = g.MeasureString(rightTag, FontManager.Caption);
                int rw = (int)rtSz.Width + 22;
                DrawGlassBadge(g, w - rw - 12, 12, rightTag);

                // Bottom-left & Bottom-right performance badges (0 FPS loss!)
                DrawGlassBadge(g, 12, h - 32, "原生画面");
                string perfTag = "硬件直通 · 零帧损";
                SizeF pfSz = g.MeasureString(perfTag, FontManager.Caption);
                int pw = (int)pfSz.Width + 22;
                DrawGlassBadge(g, w - pw - 12, h - 32, perfTag);

                // Crisp vertical divider line + liquid-glass circular drag handle
                using (Pen lp = new Pen(Color.FromArgb(220, 255, 255, 255), 1.6f))
                    g.DrawLine(lp, splitX, 0, splitX, this.Height);

                float cy = this.Height / 2f;
                float hr = (_dragging || _hovered) ? 15f : 13f;
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(195, 20, 20, 24)))
                    g.FillEllipse(hb, splitX - hr, cy - hr, hr * 2f, hr * 2f);
                using (Pen hp = new Pen(Color.FromArgb(235, 255, 255, 255), 1.5f))
                    g.DrawEllipse(hp, splitX - hr, cy - hr, hr * 2f, hr * 2f);

                // Left/Right chevron arrows inside handle
                using (Pen ap = new Pen(Color.White, 1.4f))
                {
                    ap.StartCap = LineCap.Round; ap.EndCap = LineCap.Round;
                    g.DrawLines(ap, new PointF[] { new PointF(splitX - 3.5f, cy - 3.2f), new PointF(splitX - 6.5f, cy), new PointF(splitX - 3.5f, cy + 3.2f) });
                    g.DrawLines(ap, new PointF[] { new PointF(splitX + 3.5f, cy - 3.2f), new PointF(splitX + 6.5f, cy), new PointF(splitX + 3.5f, cy + 3.2f) });
                }

                g.ResetClip();

                using (Pen bp = new Pen(LiquidTheme.BorderHairline, 1f))
                    g.DrawPath(bp, clip);
            }
        }

        private static void DrawGlassBadge(Graphics g, int x, int y, string text)
        {
            SizeF sz = g.MeasureString(text, FontManager.Caption);
            int bw = (int)sz.Width + 18;
            int bh = 22;
            using (GraphicsPath p = LiquidTheme.RoundedRect(x, y, bw, bh, 11f))
            {
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(155, 14, 14, 18)))
                    g.FillPath(bg, p);
                using (Pen bp = new Pen(Color.FromArgb(75, 255, 255, 255), 1f))
                    g.DrawPath(bp, p);
            }
            TextRenderer.DrawText(g, text, FontManager.Caption, new Rectangle(x, y, bw, bh), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        /// <summary>
        /// Procedurally paints 4 rich, realistic game-lighting test scenes (hazy desert, cyberpunk neon, forest foliage, dark corridor)
        /// so users immediately see highlight recovery, shadow lift, vibrance, and de-haze differences!
        /// </summary>
        private static Bitmap RenderGameScene(int scene, int w, int h)
        {
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (scene == 0) // 沙漠日间 (Tactical FPS daylight haze & bright sky)
                {
                    using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, w, h / 2 + 20),
                        Color.FromArgb(155, 182, 206), Color.FromArgb(228, 224, 212), 90f))
                        g.FillRectangle(sky, 0, 0, w, h / 2 + 20);
                    using (LinearGradientBrush sand = new LinearGradientBrush(new Rectangle(0, h / 2, w, h / 2),
                        Color.FromArgb(178, 162, 138), Color.FromArgb(118, 102, 84), 90f))
                        g.FillRectangle(sand, 0, h / 2, w, h / 2);

                    // Distant structures & shadow alleys
                    using (SolidBrush b1 = new SolidBrush(Color.FromArgb(148, 136, 120)))
                        g.FillRectangle(b1, 30, 88, 130, 120);
                    using (SolidBrush b2 = new SolidBrush(Color.FromArgb(124, 112, 98)))
                        g.FillRectangle(b2, 360, 74, 150, 134);
                    using (SolidBrush sh = new SolidBrush(Color.FromArgb(52, 48, 44)))
                    {
                        g.FillRectangle(sh, 160, 130, 68, 86);
                        g.FillRectangle(sh, 295, 138, 65, 78);
                    }
                    // Bright sunlit highlight & tactical crate accent
                    using (SolidBrush sun = new SolidBrush(Color.FromArgb(248, 245, 232)))
                        g.FillEllipse(sun, 225, 28, 66, 66);
                    using (SolidBrush crate = new SolidBrush(Color.FromArgb(74, 112, 92)))
                        g.FillRectangle(crate, 210, 194, 96, 52);
                    using (SolidBrush red = new SolidBrush(Color.FromArgb(176, 82, 74)))
                        g.FillRectangle(red, 86, 174, 46, 54);
                }
                else if (scene == 1) // 赛博夜景 (Neon street + deep shadow)
                {
                    using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h),
                        Color.FromArgb(18, 22, 34), Color.FromArgb(30, 26, 44), 90f))
                        g.FillRectangle(bg, 0, 0, w, h);
                    using (SolidBrush bldg = new SolidBrush(Color.FromArgb(26, 30, 42)))
                    {
                        g.FillRectangle(bldg, 20, 30, 125, 210);
                        g.FillRectangle(bldg, 385, 22, 135, 218);
                        g.FillRectangle(bldg, 185, 68, 160, 150);
                    }
                    // Neon signs (cyan, magenta, amber)
                    using (SolidBrush cyan = new SolidBrush(Color.FromArgb(62, 196, 218)))
                        g.FillRectangle(cyan, 44, 78, 72, 24);
                    using (SolidBrush mag = new SolidBrush(Color.FromArgb(212, 72, 146)))
                        g.FillRectangle(mag, 405, 66, 86, 26);
                    using (SolidBrush amb = new SolidBrush(Color.FromArgb(232, 168, 64)))
                        g.FillRectangle(amb, 224, 108, 84, 20);
                    // Wet street reflections
                    using (LinearGradientBrush road = new LinearGradientBrush(new Rectangle(0, 210, w, 100),
                        Color.FromArgb(34, 38, 52), Color.FromArgb(18, 20, 28), 90f))
                        g.FillRectangle(road, 0, 210, w, 100);
                    using (SolidBrush rc = new SolidBrush(Color.FromArgb(70, 62, 196, 218)))
                        g.FillRectangle(rc, 54, 226, 58, 64);
                    using (SolidBrush rm = new SolidBrush(Color.FromArgb(70, 212, 72, 146)))
                        g.FillRectangle(rm, 412, 224, 72, 68);
                }
                else if (scene == 2) // 森林光影 (Open-world foliage & misty horizon)
                {
                    using (LinearGradientBrush sky = new LinearGradientBrush(new Rectangle(0, 0, w, h / 2),
                        Color.FromArgb(118, 154, 188), Color.FromArgb(196, 214, 218), 90f))
                        g.FillRectangle(sky, 0, 0, w, h / 2);
                    using (LinearGradientBrush hill = new LinearGradientBrush(new Rectangle(0, h / 2 - 24, w, h / 2 + 24),
                        Color.FromArgb(84, 114, 78), Color.FromArgb(44, 66, 46), 90f))
                        g.FillRectangle(hill, 0, h / 2 - 24, w, h / 2 + 24);
                    using (SolidBrush tree = new SolidBrush(Color.FromArgb(36, 54, 38)))
                    {
                        g.FillPolygon(tree, new Point[] { new Point(80, 74), new Point(30, 215), new Point(130, 215) });
                        g.FillPolygon(tree, new Point[] { new Point(450, 68), new Point(390, 220), new Point(510, 220) });
                        g.FillPolygon(tree, new Point[] { new Point(180, 100), new Point(136, 205), new Point(224, 205) });
                    }
                    using (SolidBrush path = new SolidBrush(Color.FromArgb(148, 134, 110)))
                        g.FillPolygon(path, new Point[] { new Point(252, 165), new Point(288, 165), new Point(358, 310), new Point(182, 310) });
                }
                else // 室内暗角 (Shadow-lift / enemy visibility test)
                {
                    using (LinearGradientBrush wall = new LinearGradientBrush(new Rectangle(0, 0, w, h),
                        Color.FromArgb(32, 34, 38), Color.FromArgb(18, 20, 24), 90f))
                        g.FillRectangle(wall, 0, 0, w, h);
                    using (SolidBrush room = new SolidBrush(Color.FromArgb(24, 26, 30)))
                        g.FillRectangle(room, 90, 42, 360, 206);
                    using (SolidBrush win = new SolidBrush(Color.FromArgb(215, 228, 240)))
                        g.FillRectangle(win, 224, 62, 92, 64);
                    // Dark corner silhouette target
                    using (SolidBrush darkCorner = new SolidBrush(Color.FromArgb(16, 17, 20)))
                        g.FillRectangle(darkCorner, 108, 120, 88, 128);
                    using (SolidBrush target = new SolidBrush(Color.FromArgb(46, 52, 60)))
                    {
                        g.FillEllipse(target, 138, 146, 26, 26);
                        g.FillRectangle(target, 130, 174, 42, 62);
                    }
                    using (SolidBrush floor = new SolidBrush(Color.FromArgb(38, 40, 46)))
                        g.FillPolygon(floor, new Point[] { new Point(90, 248), new Point(450, 248), new Point(w, h), new Point(0, h) });
                }
            }
            return bmp;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_origBmp != null) { _origBmp.Dispose(); _origBmp = null; }
                if (_filtBmp != null) { _filtBmp.Dispose(); _filtBmp = null; }
            }
            base.Dispose(disposing);
        }
    }
}
