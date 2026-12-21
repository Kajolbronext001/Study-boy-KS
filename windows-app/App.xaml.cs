using System;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using StudyZone.Services;

namespace StudyZone
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Unlock full GPU hardware rendering at monitor's native refresh rate (50Hz–144Hz+)
            RenderOptions.ProcessRenderMode = RenderMode.Default;

            DispatcherUnhandledException += OnUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainException;

            MainWindow window = new MainWindow(e.Args);
            MainWindow = window;
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Failsafe: always restore Windows power & sleep settings on exit
            PowerHelper.AllowSleep();
            base.OnExit(e);
        }

        private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            LogError(e.Exception);
            MessageBox.Show(
                "Study Zone encountered an unexpected error:\n" + e.Exception.Message +
                "\n\nDetails were saved to %LocalAppData%\\StudyZone\\error.log.",
                "Study Zone",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            e.Handled = true;
        }

        private void OnDomainException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception ex)
            {
                LogError(ex);
            }
            PowerHelper.AllowSleep();
        }

        private static void LogError(Exception ex)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "StudyZone");
                Directory.CreateDirectory(dir);
                string logPath = Path.Combine(dir, "error.log");
                File.AppendAllText(
                    logPath,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch
            {
                // Never crash while logging
            }
        }
    }
}
