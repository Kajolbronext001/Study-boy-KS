using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace StudyZone.Services
{
    /// <summary>
    /// Applies Windows 10/11 native DWM dark/light title bar, rounded corners,
    /// and subtle Windows 11 Mica/Acrylic backdrop safely.
    /// </summary>
    public static class DwmHelper
    {
        private const int DWMWA_USE_IMMUTABLE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMUTABLE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        private const int DWMWCP_ROUND = 2;
        private const int DWMSBT_MAINWINDOW = 2; // Mica
        private const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyWindowChrome(Window window, bool useDarkTitleBar, bool useAcrylicBackdrop = false)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;

                int dark = useDarkTitleBar ? 1 : 0;
                int hr = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMUTABLE_DARK_MODE, ref dark, sizeof(int));
                if (hr != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMUTABLE_DARK_MODE_BEFORE_20H1, ref dark, sizeof(int));
                }

                // Windows 11 rounded corners (harmlessly ignored on Windows 10)
                int round = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

                // Windows 11 22H2+ native Mica/Acrylic backdrop (harmlessly ignored on older builds)
                int backdrop = useAcrylicBackdrop ? DWMSBT_TRANSIENTWINDOW : DWMSBT_MAINWINDOW;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
            }
            catch
            {
                // Safely ignore on older builds or unsupported drivers
            }
        }
    }
}
