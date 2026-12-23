using System.Runtime.InteropServices;

namespace AgyPet.Native;

// True while a fullscreen app, game or presentation is in front (the same signal Windows uses to hold notifications).
public static class FullscreenState
{
    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    private const int QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4;

    // Only a full-screen 3D app, which in practice means a game. Games in a borderless window don't count.
    public static bool IsGame()
    {
        try { return SHQueryUserNotificationState(out int state) == 0 && state == QUNS_RUNNING_D3D_FULL_SCREEN; }
        catch { return false; }
    }

    public static bool IsActive()
    {
        try
        {
            return SHQueryUserNotificationState(out int state) == 0
                && state is QUNS_BUSY or QUNS_RUNNING_D3D_FULL_SCREEN or QUNS_PRESENTATION_MODE;
        }
        catch { return false; }
    }
}
