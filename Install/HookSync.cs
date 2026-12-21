using System;
using AgyPet.Config;
using AgyPet.Utils;

namespace AgyPet.Install;

// The Antigravity switch owns the hooks: on adds them (if Antigravity is here), off removes them.
public static class HookSync
{
    public enum Change { None, Install, Uninstall }

    public static Change Decide(bool enabled, bool antigravityInstalled, bool hooksInstalled) =>
        enabled && antigravityInstalled && !hooksInstalled ? Change.Install
        : !enabled && hooksInstalled ? Change.Uninstall
        : Change.None;

    public static (bool success, string message) Apply(bool enabled)
    {
        try
        {
            return Decide(enabled, AntigravityProbe.IsInstalled(), HookInstaller.IsInstalled()) switch
            {
                Change.Install => HookInstaller.Install(),
                Change.Uninstall => HookInstaller.Uninstall(),
                _ => (true, "Hooks already match the Antigravity setting.")
            };
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    // Keeps the hooks in step with Settings from now on.
    public static void Watch()
    {
        SettingsService.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsService.EnableAntigravity))
                Apply(SettingsService.Instance.EnableAntigravity);
        };
    }
}
