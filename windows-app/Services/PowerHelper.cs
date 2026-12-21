using System;
using System.Runtime.InteropServices;

namespace StudyZone.Services
{
    /// <summary>
    /// Prevents Windows display sleep and lock screen while actively reading a PDF/book.
    /// Restores Windows' original power and screen-timeout settings immediately on exit.
    /// </summary>
    public static class PowerHelper
    {
        [Flags]
        private enum EXECUTION_STATE : uint
        {
            ES_AWAYMODE_REQUIRED = 0x00000040,
            ES_CONTINUOUS = 0x80000000,
            ES_DISPLAY_REQUIRED = 0x00000002,
            ES_SYSTEM_REQUIRED = 0x00000001
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern EXECUTION_STATE SetThreadExecutionState(EXECUTION_STATE esFlags);

        private static bool _isPreventingSleep;

        public static void PreventSleep()
        {
            if (_isPreventingSleep) return;
            try
            {
                SetThreadExecutionState(
                    EXECUTION_STATE.ES_CONTINUOUS |
                    EXECUTION_STATE.ES_DISPLAY_REQUIRED |
                    EXECUTION_STATE.ES_SYSTEM_REQUIRED);
                _isPreventingSleep = true;
            }
            catch
            {
                // Safely ignore on restricted environments
            }
        }

        public static void AllowSleep()
        {
            if (!_isPreventingSleep) return;
            try
            {
                SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS);
                _isPreventingSleep = false;
            }
            catch
            {
                // Safely ignore on restricted environments
            }
        }
    }
}
