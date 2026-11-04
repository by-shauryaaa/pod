using AgyPet.Config;
using AgyPet.State;

namespace AgyPet;

// When the whole pod steps aside: "Pause the pod" (both menus) and Settings → Pod & tray → Hide during full-screen apps.
// An approval waiting for an answer always shows, so an agent is never blocked by a hidden pod.
public partial class MainWindow
{
    // Public for tests and the menus.
    public bool IsPodHidden()
    {
        if (PetStateManager.Instance.PendingCount > 0) return false;
        return PodPause.IsPaused || (SettingsService.Instance.HideInFullscreen && _aodFullscreen);
    }
}
