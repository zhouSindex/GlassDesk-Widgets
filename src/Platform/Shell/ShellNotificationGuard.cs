using System;
using System.Runtime.InteropServices;

namespace GlassDesk
{
    /// <summary>
    /// Group E3: Queries Windows Shell user notification state (SHQueryUserNotificationState)
    /// to automatically suppress Easter eggs and sounds during fullscreen games, D3D apps, or presentations.
    /// </summary>
    public static class ShellNotificationGuard
    {
        private const int QUNS_NOT_PRESENT = 1;
        private const int QUNS_BUSY = 2;
        private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
        private const int QUNS_PRESENTATION_MODE = 4;

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);

        public static bool IsUserBusyOrFullscreen()
        {
            try
            {
                int state;
                int hr = SHQueryUserNotificationState(out state);
                if (hr == 0)
                {
                    if (state == QUNS_BUSY || state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_PRESENTATION_MODE || state == QUNS_NOT_PRESENT)
                        return true;
                }
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "ShellGuard.QUNS");
            }
            return RenderPerformance.AvoidFullscreenFocus && NativeMethods.IsAnyMonitorOccupiedByFullscreenApp();
        }
    }
}
