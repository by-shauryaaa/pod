using AgyPet.Utils;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Calendar;
using AgyPet.Modules.Scrobbler;
using AgyPet.Native;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class PrivacyPage : SettingsPage
{
    public override string Id => "privacy";

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;

    // Controls
    private CheckBox _privacySwitch = null!;
    private TextBox _hotkeyBox = null!;
    private TextBlock _hotkeyDescTb = null!;
    private System.Windows.Controls.Button _clearHotkeyBtn = null!;
    private CheckBox _toastsSwitch = null!;
    private CheckBox _dndSwitch = null!;
    private TextBlock _accountsDescTb = null!;
    private TextBlock _cacheDescTb = null!;
    private readonly Dictionary<string, CheckBox> _hideSwitches = new();
    private TextBlock _lastFmDescTb = null!;

    private PropertyChangedEventHandler? _settingsHandler;
    private EventHandler? _shortcutHandler;
    private EventHandler? _scrobblerStatusHandler;
    private bool _loading;

    private static ScrobblerModule? ScrobblerModule => ModuleRegistry.Get(ScrobblerModule.ModuleId) as ScrobblerModule;

    public PrivacyPage(Action<string> navigate)
    {
        _navigate = navigate;

        _mainStack = SettingsUi.Page("Privacy & data", "One privacy switch for the whole pod, and what it keeps on this PC.");
        Content = _mainStack;

        BuildPrivacyModeSection();
        BuildNotificationsSection();
        BuildKeyboardSection();
        BuildStorageSection();
    }

    private void BuildPrivacyModeSection()
    {
        // Privacy switch
        _privacySwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.PrivacyMode, on =>
        {
            if (_loading) return;
            SettingsService.Instance.PrivacyMode = on;
        }, "Privacy mode");

        var privacyRow = SettingsUi.Row(
            "Privacy mode",
            "For screen sharing. Also in both right-click menus.",
            _privacySwitch);

        // Shortcut row
        _hotkeyDescTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");

        _hotkeyBox = new TextBox
        {
            Width = 180,
            Height = 32,
            IsReadOnly = true,
            TextAlignment = TextAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(2),
            Cursor = Cursors.Hand
        };
        _hotkeyBox.SetResourceReference(StyleProperty, "PsTextBox");
        AutomationProperties.SetName(_hotkeyBox, "Privacy shortcut key");

        _hotkeyBox.PreviewKeyDown += (sender, e) =>
        {
            e.Handled = true;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.Tab or Key.Escape && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = key == Key.Escape; return; }
            string? gesture = GlobalHotkeys.Format(Keyboard.Modifiers, key);
            if (gesture == null)
            {
                _hotkeyDescTb.Text = "Use at least one of Ctrl, Alt, Shift or Win with a key.";
                return;
            }
            SettingsService.Instance.PrivacyHotkey = gesture;
            _hotkeyBox.Text = gesture;
            RefreshHotkeyStatus();
        };

        _clearHotkeyBtn = SettingsUi.Button("Clear", () =>
        {
            SettingsService.Instance.PrivacyHotkey = "";
            _hotkeyBox.Text = "Not set";
            RefreshHotkeyStatus();
        }, "Clear shortcut");

        var shortcutRow = SettingsUi.RowWithDesc("Shortcut", _hotkeyDescTb, _hotkeyBox, _clearHotkeyBtn);

        // While it's on, hide: one switch per area (Utils/PodPrivacy).
        var hideBlock = new StackPanel { Margin = new Thickness(16, 6, 16, 12) };
        var hideTitle = SettingsUi.CreateTextBlock("While it's on, hide", 12, FontWeights.Medium, "Ps.TextSecondary");
        hideTitle.Margin = new Thickness(0, 0, 0, 8);
        hideBlock.Children.Add(hideTitle);

        var grid = new UniformGrid { Columns = 2 };
        foreach (var (area, label, _) in PodPrivacy.Areas.Where(a => a.Area != PodPrivacy.Dictation || SettingsService.Instance.DictationAvailable))
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 12, 4) };
            var cb = SettingsUi.Switch(PodPrivacy.HidesByChoice(area), on =>
            {
                if (_loading) return;
                SettingsService.Instance.SetPrivacyHide(area, on);
            }, $"Hide {label}");
            cb.VerticalAlignment = VerticalAlignment.Center;
            cb.Margin = new Thickness(0, 0, 8, 0);
            _hideSwitches[area] = cb;
            var chip = SettingsUi.ModChip(ModColors.Get(area), SettingsIcons.ForMod(area), 28);
            chip.Margin = new Thickness(0, 0, 8, 0);
            var tb = SettingsUi.CreateTextBlock(label, 13, FontWeights.Medium, "Ps.Text");
            tb.VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(cb);
            p.Children.Add(chip);
            p.Children.Add(tb);
            grid.Children.Add(p);
        }
        hideBlock.Children.Add(grid);
        var soonHideBlock = hideBlock;

        var card = SettingsUi.Card(privacyRow, shortcutRow, soonHideBlock);
        var sec = SettingsUi.Section("PRIVACY MODE", card);
        sec.Tag = "privacy";
        _mainStack.Children.Add(sec);
    }

    private void BuildKeyboardSection()
    {
        var sec = SettingsUi.Section("YOUR KEYBOARD", SettingsUi.Card(SettingsUi.Row("Key presses",
            "To show Caps Lock and Num Lock, Windows tells pod about every key press. pod checks whether it was one of those two and ignores the rest. "
            + "Nothing is kept. With both switched off in System, pod isn\u2019t told.",
            SettingsUi.Button("System", () => _navigate("system"), "Open System settings"))));
        sec.Tag = "keyboard";
        _mainStack.Children.Add(sec);
    }

    private void BuildNotificationsSection()
    {
        _toastsSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.EnableToasts, on =>
        {
            if (_loading) return;
            SettingsService.Instance.EnableToasts = on;
        }, "Windows notifications");

        var toastsRow = SettingsUi.Row(
            "Windows notifications",
            "Master switch. Each mod's page chooses what it notifies about.",
            _toastsSwitch);

        _dndSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.ToastDoNotDisturb, on =>
        {
            if (_loading) return;
            SettingsService.Instance.ToastDoNotDisturb = on;
        }, "Do not disturb");

        var dndRow = SettingsUi.Row(
            "Do not disturb",
            "Silence pod's notifications without changing anything else",
            _dndSwitch);

        var card = SettingsUi.Card(toastsRow, dndRow);
        var sec = SettingsUi.Section("NOTIFICATIONS", card);
        sec.Tag = "notifications";
        _mainStack.Children.Add(sec);
    }

    private void BuildStorageSection()
    {
        // Google accounts
        var calChip = SettingsUi.ModChip(ModColors.Calendar, SettingsIcons.Calendar, 28);
        _accountsDescTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        var manageCalBtn = SettingsUi.Button("Manage", () => _navigate("calendar"), "Manage Google accounts");
        var calRow = SettingsUi.Row(calChip, "Google accounts", _accountsDescTb, manageCalBtn);

        // Last.fm key
        var musChip = SettingsUi.ModChip(ModColors.Music, SettingsIcons.Music, 28);
        _lastFmDescTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        var manageMusBtn = SettingsUi.Button("Manage", () => _navigate("music"), "Manage Last.fm key");
        var musRow = SettingsUi.Row(musChip, "Last.fm key", _lastFmDescTb, manageMusBtn);

        // Neutral folder chip
        var folderChip = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            VerticalAlignment = VerticalAlignment.Center
        };
        folderChip.SetResourceReference(BackgroundProperty, "Ps.ChipBg");
        var folderPath = new Path
        {
            Data = SettingsIcons.Folder,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        folderPath.SetResourceReference(Path.FillProperty, "Ps.Text");
        folderChip.Child = folderPath;

        _cacheDescTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        _cacheDescTb.TextWrapping = TextWrapping.Wrap;
        var clearCacheBtn = SettingsUi.Button("Clear", ClearCacheAndLogs, "Clear cache and logs");
        var cacheRow = SettingsUi.Row(folderChip, "Cache and logs", _cacheDescTb, clearCacheBtn);
        RefreshCacheSize();

        // Erase everything
        var eraseBtn = SettingsUi.ButtonDanger("Erase…", EraseEverything, "Erase everything");
        var eraseRow = SettingsUi.Row("Erase everything", "Signs out of every account, deletes settings, cache and logs, and restarts pod", eraseBtn);

        var card = SettingsUi.Card(calRow, musRow, cacheRow, eraseRow);
        var sec = SettingsUi.Section("STORED ON THIS PC", card);
        sec.Tag = "storage";
        _mainStack.Children.Add(sec);
    }

    private void RefreshHotkeyStatus()
    {
        string hotkey = SettingsService.Instance.PrivacyHotkey;
        _hotkeyBox.Text = string.IsNullOrEmpty(hotkey) ? "Not set" : hotkey;
        _hotkeyDescTb.Text = string.IsNullOrEmpty(hotkey) ? "No shortcut. Click the box and press a key combination."
            : PrivacyShortcut.HotkeyFailed ? "That shortcut is used by another app. Choose a different one."
            : "Click the box and press a key combination to change it";
    }

    private void RefreshCacheSize()
    {
        long size = AppDataStore.CacheAndLogSize();
        _cacheDescTb.Text = "Saved Calendar events, crash reports and approval logs · "
            + (size == 0 ? "empty" : AppDataStore.FormatSize(size));
    }

    private void ClearCacheAndLogs()
    {
        int failed = AppDataStore.ClearCacheAndLogs();
        RefreshCacheSize();
        if (failed > 0) _cacheDescTb.Text += $" · {failed} file{(failed == 1 ? "" : "s")} in use, try again later";
    }

    private async void EraseEverything()
    {
        var owner = Window.GetWindow(this);
        if (MessageBox.Show(owner!,
                "Erase everything pod keeps on this PC?\n\nThis signs out of Google and Last.fm, deletes your settings, cache, logs and Dictation\u2019s speech model, "
                + "and restarts pod. Antigravity hooks stay installed.",
                "Erase everything", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        // Dictation holds its model open, and would start it again at the next key press.
        (ModuleRegistry.Get(AgyPet.Modules.Dictation.DictationModule.ModuleId) as AgyPet.Modules.Dictation.DictationModule)?.Stop();
        await AppDataStore.EraseEverythingAsync();
        AppDataStore.Restart();
    }

    private void RefreshStorageStatus()
    {
        var c = SettingsService.Instance.Calendar;
        int count = c.Accounts.Count;
        _accountsDescTb.Text = $"Sign-in tokens in Windows Credential Manager · {count} connected";

        bool lastFmConnected = ScrobblerModule?.IsConnected == true;
        _lastFmDescTb.Text = $"In Windows Credential Manager · {(lastFmConnected ? "Connected" : "Not connected")}";
    }

    public override void Load()
    {
        _settingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Calendar) or nameof(SettingsService.CalendarEnabled)
                or nameof(SettingsService.PrivacyMode) or nameof(SettingsService.PrivacyHotkey) or nameof(SettingsService.PrivacyHides)
                or nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb))
            {
                Dispatcher.BeginInvoke(OnSettingsReload);
            }
        };
        SettingsService.Instance.PropertyChanged += _settingsHandler;

        _shortcutHandler = (_, _) => Dispatcher.BeginInvoke(RefreshHotkeyStatus);
        PrivacyShortcut.Changed += _shortcutHandler;

        if (ScrobblerModule is { } scrobbler)
        {
            _scrobblerStatusHandler = (_, _) => Dispatcher.BeginInvoke(RefreshStorageStatus);
            scrobbler.StatusChanged += _scrobblerStatusHandler;
        }

        OnSettingsReload();
    }

    private void OnSettingsReload()
    {
        _loading = true;
        try
        {
            _privacySwitch.IsChecked = SettingsService.Instance.PrivacyMode;
            _toastsSwitch.IsChecked = SettingsService.Instance.EnableToasts;
            _dndSwitch.IsChecked = SettingsService.Instance.ToastDoNotDisturb;
            RefreshHotkeyStatus();
            RefreshStorageStatus();
            RefreshCacheSize();
            foreach (var (area, cb) in _hideSwitches) cb.IsChecked = PodPrivacy.HidesByChoice(area);
        }
        finally
        {
            _loading = false;
        }
    }

    public override void Dispose()
    {
        if (_settingsHandler != null)
        {
            SettingsService.Instance.PropertyChanged -= _settingsHandler;
            _settingsHandler = null;
        }

        if (_shortcutHandler != null)
        {
            PrivacyShortcut.Changed -= _shortcutHandler;
            _shortcutHandler = null;
        }

        if (_scrobblerStatusHandler != null && ScrobblerModule is { } scrobbler)
        {
            scrobbler.StatusChanged -= _scrobblerStatusHandler;
            _scrobblerStatusHandler = null;
        }
    }
}
