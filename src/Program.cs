using System;
using System.Threading;
using System.Windows.Forms;
using Yozh.Core;
using Yozh.Shell;

namespace Yozh
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            // The DPI mode must be set before any window is created.
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool isFirstInstance;
            using (var singleInstance = new Mutex(true, "Local\\Yozh.VoiceInput", out isFirstInstance))
            {
                if (!isFirstInstance)
                {
                    MessageBox.Show("Yozh уже запущен. Значок программы находится в области уведомлений (возле часов).",
                        AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Logger.Error(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Logger.Error(e.ExceptionObject as Exception);

                using (var host = new TrayHost())
                {
                    Application.Run(host);
                }
            }
        }
    }
}
