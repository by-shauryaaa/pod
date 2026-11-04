using System;
using System.ComponentModel;
using AgyPet.Config;

namespace AgyPet.Utils;

// The privacy mode shortcut, registered by the app so it works whichever mods are on.
// The flag and gesture are still stored in Calendar settings (PrivacyMode, PrivacyHotkey).
public static class PrivacyShortcut
{
    public const int Id = 0xCA1;

    private static bool _initialized;
    private static string _registered = "";

    public static bool IsRegistered { get; private set; }
    public static bool HotkeyFailed { get; private set; }
    public static event EventHandler? Changed;

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        SettingsService.Instance.PropertyChanged += OnSettingsChanged;
        Register();
    }

    public static void Dispose()
    {
        if (!_initialized) return;
        _initialized = false;
        SettingsService.Instance.PropertyChanged -= OnSettingsChanged;
        GlobalHotkeys.Unregister(Id);
        _registered = "";
        IsRegistered = HotkeyFailed = false;
    }

    public static void Toggle() => SettingsService.Instance.UpdateCalendar(c => c.PrivacyMode = !c.PrivacyMode);

    private static void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if ((e.PropertyName is nameof(SettingsService.Calendar) or nameof(SettingsService.CurrentConfig) or null or "")
            && (SettingsService.Instance.Calendar.PrivacyHotkey ?? "") != _registered) Register();
    }

    private static void Register()
    {
        string gesture = SettingsService.Instance.Calendar.PrivacyHotkey ?? "";
        _registered = gesture;
        if (string.IsNullOrWhiteSpace(gesture))
        {
            GlobalHotkeys.Unregister(Id);
            IsRegistered = HotkeyFailed = false;
        }
        else
        {
            IsRegistered = GlobalHotkeys.Register(Id, gesture, Toggle);
            HotkeyFailed = !IsRegistered;
        }
        Changed?.Invoke(null, EventArgs.Empty);
    }
}
