using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GameFilterStudio
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        private static MainForm _mainForm;

        [STAThread]
        static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }

            bool startMinimized = false;
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase))
                        startMinimized = true;
                }
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "GameFilterStudio_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("MD Filter 已在运行中，请检查屏幕右下角系统托盘图标。", "提示",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                AppDomain.CurrentDomain.UnhandledException += (s, e) => SafeCleanup();
                Application.ThreadException += (s, e) =>
                {
                    SafeCleanup();
                    MessageBox.Show("发生异常，已自动还原屏幕色彩：\n" + e.Exception.Message,
                        "MD Filter", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                };

                _mainForm = new MainForm(startMinimized);
                Application.Run(_mainForm);
            }
        }

        private static void SafeCleanup()
        {
            try
            {
                if (_mainForm != null && !_mainForm.IsDisposed)
                    _mainForm.Close();
            }
            catch { }
        }
    }
}
