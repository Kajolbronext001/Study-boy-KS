using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace StudyZone
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainException;

            MainWindow window = new MainWindow(e.Args);
            MainWindow = window;
            window.Show();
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
