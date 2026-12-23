using System.Windows;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Native;
using AgyPet.State;
using AgyPet.Views;

namespace AgyPet;

// When the whole pod steps aside: "Pause the pod" (both menus) and Settings → Pod & tray → Hide during full-screen apps.
public partial class MainWindow
{
    private bool _paused, _modulesStarted;

    // Public for tests and the menus. Full-screen hiding still lets an approval through; a pause doesn't, because
    // Antigravity asks in its own window as well.
    public bool IsPodHidden()
    {
        if (PodPause.IsPaused) return true;
        if (PetStateManager.Instance.PendingCount > 0) return false;
        return SettingsService.Instance.HideInFullscreen && _aodFullscreen;
    }

    private void StartModules()
    {
        _modulesStarted = true;
        foreach (var module in ModuleRegistry.Modules.OfType<IModuleLifecycle>()) module.Start();
    }

    // Paused, pod is only its tray icon: nothing on screen, no mod running, no notifications, nothing checked.
    private void ApplyPause()
    {
        if (_paused == PodPause.IsPaused) return;
        _paused = PodPause.IsPaused;
        _nativeApprovals.Paused = _paused;
        if (_paused)
        {
            if (_launcher.IsOpen) CloseModuleDrawer();
            _demoTimer?.Stop();
            foreach (var window in Application.Current.Windows.OfType<Window>().Where(w => w is PodFullscreenWindow or EventDetailsWindow).ToArray())
                window.Close();
            if (_modulesStarted)
                foreach (var module in ModuleRegistry.Modules.OfType<IModuleLifecycle>()) module.Stop();
            PetStateManager.Instance.SyncNativeApprovals(Array.Empty<NativeApproval>());
        }
        else if (_modulesStarted) StartModules();
        PauseFestive(_paused);
        PauseSnow(_paused);
        EdgeLightTick();
    }
}
