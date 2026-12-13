using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GameFilterStudio
{
    public static class ForegroundProcessHelper
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        public static string GetActiveProcessName()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return string.Empty;
                uint pid = 0;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return string.Empty;
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return p.ProcessName ?? string.Empty;
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        public static List<string> GetRunningWindowedProcesses()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Process[] procs = Process.GetProcesses();
                foreach (Process p in procs)
                {
                    try
                    {
                        if (p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrEmpty(p.ProcessName))
                        {
                            string name = p.ProcessName;
                            if (!string.Equals(name, "GameFilterStudio", StringComparison.OrdinalIgnoreCase)
                                && !string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase)
                                && !string.Equals(name, "TextInputHost", StringComparison.OrdinalIgnoreCase)
                                && !string.Equals(name, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                            {
                                set.Add(name);
                            }
                        }
                    }
                    catch { }
                    finally
                    {
                        p.Dispose();
                    }
                }
            }
            catch { }

            List<string> list = new List<string>(set);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public static GameBinding FindRunningBoundGame(List<GameBinding> bindings)
        {
            if (bindings == null || bindings.Count == 0) return null;
            try
            {
                Process[] procs = Process.GetProcesses();
                try
                {
                    foreach (Process p in procs)
                    {
                        string pname = null;
                        try { pname = p.ProcessName; } catch { }
                        if (string.IsNullOrEmpty(pname)) continue;
                        foreach (GameBinding b in bindings)
                        {
                            if (b.Enabled && string.Equals(b.ProcessName, pname, StringComparison.OrdinalIgnoreCase))
                                return b;
                        }
                    }
                }
                finally
                {
                    foreach (Process p in procs) { try { p.Dispose(); } catch { } }
                }
            }
            catch { }
            return null;
        }
    }

    /// <summary>
    /// Non-activating, click-through top-center OSD notification banner for in-game feedback.
    /// </summary>
    public class OsdToastForm : Form
    {
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        private const int SW_SHOWNOACTIVATE = 4;

        private string _message = "";
        private Color _accent = Color.FromArgb(0, 212, 170);
        private Timer _timer;
        private int _ticksLeft;

        public OsdToastForm()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.StartPosition = FormStartPosition.Manual;
            this.BackColor = Color.FromArgb(16, 20, 30);
            this.Size = new Size(360, 44);
            this.DoubleBuffered = true;
            this.Opacity = 0.0;

            _timer = new Timer();
            _timer.Interval = 40;
            _timer.Tick += Timer_Tick;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public void ShowMessage(string msg, Color accentColor)
        {
            _message = msg;
            _accent = accentColor;

            // Measure width cleanly
            using (Graphics g = this.CreateGraphics())
            using (Font f = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold))
            {
                SizeF sz = g.MeasureString(msg, f);
                int w = Math.Max(260, Math.Min(600, (int)sz.Width + 56));
                this.Size = new Size(w, 44);
            }

            Rectangle screen = Screen.PrimaryScreen.Bounds;
            this.Location = new Point(screen.Left + (screen.Width - this.Width) / 2, screen.Top + 36);
            this.Opacity = 0.92;
            _ticksLeft = 45; // ~1.8 seconds hold + fade

            if (!this.Visible)
                ShowWindow(this.Handle, SW_SHOWNOACTIVATE);

            this.Invalidate();
            _timer.Start();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            _ticksLeft--;
            if (_ticksLeft <= 12 && _ticksLeft > 0)
            {
                this.Opacity = 0.92 * (_ticksLeft / 12.0);
            }
            else if (_ticksLeft <= 0)
            {
                _timer.Stop();
                this.Hide();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Rectangle r = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(16, 20, 30)))
                g.FillRectangle(bg, r);

            using (Pen border = new Pen(_accent, 1.5f))
                g.DrawRectangle(border, r);

            using (SolidBrush bar = new SolidBrush(_accent))
                g.FillRectangle(bar, 0, 0, 5, this.Height);

            using (Font f = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(240, 245, 252)))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(_message, f, tb, new RectangleF(8, 0, this.Width - 12, this.Height), sf);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _timer != null)
            {
                _timer.Stop();
                _timer.Dispose();
                _timer = null;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Click-through, zero-injection centered crosshair overlay for FPS games.
    /// </summary>
    public class CrosshairOverlayForm : Form
    {
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        private const int SW_SHOWNOACTIVATE = 4;

        private AppSettings _settings;

        public CrosshairOverlayForm(AppSettings settings)
        {
            _settings = settings;
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.StartPosition = FormStartPosition.Manual;
            this.BackColor = Color.Magenta;
            this.TransparencyKey = Color.Magenta;
            this.Size = new Size(120, 120);
            this.DoubleBuffered = true;
            CenterOnPrimaryScreen();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public void CenterOnPrimaryScreen()
        {
            Rectangle screen = Screen.PrimaryScreen.Bounds;
            this.Location = new Point(
                screen.Left + (screen.Width - this.Width) / 2,
                screen.Top + (screen.Height - this.Height) / 2);
        }

        public void RefreshOverlay(AppSettings settings)
        {
            _settings = settings;
            if (_settings == null || !_settings.CrosshairEnabled)
            {
                if (this.Visible) this.Hide();
                return;
            }

            CenterOnPrimaryScreen();
            this.Opacity = Math.Max(0.2, Math.Min(1.0, _settings.CrosshairOpacity / 100.0));
            if (!this.Visible)
                ShowWindow(this.Handle, SW_SHOWNOACTIVATE);
            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_settings == null || !_settings.CrosshairEnabled) return;

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;

            int cx = this.Width / 2;
            int cy = this.Height / 2;
            int sz = _settings.CrosshairSize;
            int th = _settings.CrosshairThickness;
            int gap = _settings.CrosshairGap;
            Color col = _settings.CrosshairColor;

            // Subtle dark outline for visibility on bright skies/snow
            using (Pen outlinePen = new Pen(Color.FromArgb(200, 10, 10, 10), th + 2))
            using (Pen mainPen = new Pen(col, th))
            using (SolidBrush outlineBrush = new SolidBrush(Color.FromArgb(200, 10, 10, 10)))
            using (SolidBrush mainBrush = new SolidBrush(col))
            {
                CrosshairStyle st = _settings.CrosshairType;
                if (st == CrosshairStyle.Cross || st == CrosshairStyle.CrossDot || st == CrosshairStyle.TShape)
                {
                    // Left, Right, Bottom
                    DrawLinePair(g, outlinePen, mainPen, cx - gap - sz, cy, cx - gap, cy);
                    DrawLinePair(g, outlinePen, mainPen, cx + gap, cy, cx + gap + sz, cy);
                    DrawLinePair(g, outlinePen, mainPen, cx, cy + gap, cx, cy + gap + sz);

                    // Top (omitted in TShape)
                    if (st != CrosshairStyle.TShape)
                        DrawLinePair(g, outlinePen, mainPen, cx, cy - gap - sz, cx, cy - gap);
                }

                if (st == CrosshairStyle.Dot || st == CrosshairStyle.CrossDot)
                {
                    int dr = Math.Max(2, th + 1);
                    g.FillEllipse(outlineBrush, cx - dr - 1, cy - dr - 1, (dr + 1) * 2, (dr + 1) * 2);
                    g.FillEllipse(mainBrush, cx - dr, cy - dr, dr * 2, dr * 2);
                }

                if (st == CrosshairStyle.Circle)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    int r = Math.Max(4, sz);
                    g.DrawEllipse(outlinePen, cx - r, cy - r, r * 2, r * 2);
                    g.DrawEllipse(mainPen, cx - r, cy - r, r * 2, r * 2);
                    g.FillEllipse(mainBrush, cx - 1, cy - 1, 3, 3);
                }
            }
        }

        private static void DrawLinePair(Graphics g, Pen outline, Pen main, int x1, int y1, int x2, int y2)
        {
            g.DrawLine(outline, x1, y1, x2, y2);
            g.DrawLine(main, x1, y1, x2, y2);
        }
    }
}
