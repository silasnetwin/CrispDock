using System.Runtime.InteropServices;

namespace CrispDock.Core;

internal static class FullscreenGuard
{
    private enum QUERY_USER_NOTIFICATION_STATE : uint
    {
        QUNS_NOT_PRESENT = 1,
        QUNS_BUSY = 2,
        QUNS_RUNNING_D3D_FULL_SCREEN = 3,
        QUNS_PRESENTATION_MODE = 4,
        QUNS_ACCEPTS_NOTIFICATIONS = 5,
        QUNS_QUIET_TIME = 6,
        QUNS_APP = 7
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE pquns);

    public static bool IsFullscreenGameActive()
    {
        try
        {
            int hr = SHQueryUserNotificationState(out var state);
            if (hr != 0) return false;
            return state == QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY
                || state == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                || state == QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE;
        }
        catch
        {
            return false;
        }
    }
}
