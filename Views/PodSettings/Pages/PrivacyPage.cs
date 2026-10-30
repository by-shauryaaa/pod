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
    private TextBlock _lastFmDescTb = null!;

    private PropertyChangedEventHandler? _settingsHandler;
    private EventHandler? _calendarStatusHandler;
    private EventHandler? _scrobblerStatusHandler;
    private bool _loading;

    private static CalendarModule? CalendarModule => ModuleRegistry.Get(CalendarModule.ModuleId) as CalendarModule;
    private static ScrobblerModule? ScrobblerModule => ModuleRegistry.Get(ScrobblerModule.ModuleId) as ScrobblerModule;

    public PrivacyPage(Action<string> navigate)
    {
        _navigate = navigate;

        _mainStack = SettingsUi.Page("Privacy & data", "One privacy switch for the whole pod, and what agPod keeps on this PC.");
        Content = _mainStack;

        BuildPrivacyModeSection();
        BuildNotificationsSection();
        BuildStorageSection();
    }

    private void BuildPrivacyModeSection()
    {
        var c = SettingsService.Instance.Calendar;

        // Privacy switch
        _privacySwitch = (CheckBox)SettingsUi.Switch(c.PrivacyMode, on =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateCalendar(cfg => cfg.PrivacyMode = on);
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
            SettingsService.Instance.UpdateCalendar(cfg => cfg.PrivacyHotkey = gesture);
            _hotkeyBox.Text = gesture;
            RefreshHotkeyStatus();
        };

        _clearHotkeyBtn = SettingsUi.Button("Clear", () =>
        {
            SettingsService.Instance.UpdateCalendar(cfg => cfg.PrivacyHotkey = "");
            _hotkeyBox.Text = "Not set";
            RefreshHotkeyStatus();
        }, "Clear shortcut");

        var shortcutRow = SettingsUi.RowWithDesc("Shortcut", _hotkeyDescTb, _hotkeyBox, _clearHotkeyBtn);

        // While it's on, hide block (Soon)
        var hideBlock = new StackPanel { Margin = new Thickness(16, 6, 16, 12) };
        var hideTitle = SettingsUi.CreateTextBlock("While it's on, hide", 12, FontWeights.Medium, "Ps.TextSecondary");
        hideTitle.Margin = new Thickness(0, 0, 0, 8);
        hideBlock.Children.Add(hideTitle);

        var grid = new UniformGrid { Columns = 2 };

        UIElement CreateHideItem(string label, Color modColor, Geometry icon, bool isChecked)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 12, 4) };
            var cb = new CheckBox { IsChecked = isChecked, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            cb.SetResourceReference(StyleProperty, "PsSwitch");
            var chip = SettingsUi.ModChip(modColor, icon, 28);
            chip.Margin = new Thickness(0, 0, 8, 0);
            var tb = SettingsUi.CreateTextBlock(label, 13, FontWeights.Medium, "Ps.Text");
            tb.VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(cb);
            p.Children.Add(chip);
            p.Children.Add(tb);
            return p;
        }

        grid.Children.Add(CreateHideItem("Calendar event titles", ModColors.Calendar, SettingsIcons.Calendar, true));
        grid.Children.Add(CreateHideItem("Download file names", ModColors.Downloads, SettingsIcons.Downloads, true));
        grid.Children.Add(CreateHideItem("Screenshot previews", ModColors.Screenshots, SettingsIcons.Screenshots, true));
        grid.Children.Add(CreateHideItem("Song and artist", ModColors.Music, SettingsIcons.Music, false));
        grid.Children.Add(CreateHideItem("Wi-Fi network name", ModColors.CaptivePortal, SettingsIcons.Wifi, false));
        grid.Children.Add(CreateHideItem("Antigravity task text", ModColors.Antigravity, SettingsIcons.Antigravity, true));

        hideBlock.Children.Add(grid);
        var soonHideBlock = SettingsUi.Soon(hideBlock);

        var card = SettingsUi.Card(privacyRow, shortcutRow, soonHideBlock);
        var sec = SettingsUi.Section("PRIVACY MODE", card);
        sec.Tag = "privacy";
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
            "Silence agPod's notifications without changing anything else",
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

        var clearCacheBtn = SettingsUi.Soon(SettingsUi.Button("Clear", () => { }, "Clear cache"));
        var cacheRow = SettingsUi.Row(folderChip, "Cache and logs", "Event cache, album art, error logs", clearCacheBtn);

        // Erase everything
        var eraseBtn = SettingsUi.Soon(SettingsUi.ButtonDanger("Erase…", () => { }, "Erase everything"));
        var eraseRow = SettingsUi.Row("Erase everything", "Signs out of every account, deletes settings, cache and logs, and restarts agPod", eraseBtn);

        var card = SettingsUi.Card(calRow, musRow, cacheRow, eraseRow);
        var sec = SettingsUi.Section("STORED ON THIS PC", card);
        sec.Tag = "storage";
        _mainStack.Children.Add(sec);
    }

    private void RefreshHotkeyStatus()
    {
        var c = SettingsService.Instance.Calendar;
        bool calEnabled = SettingsService.Instance.CalendarEnabled;
        var module = CalendarModule;

        _hotkeyBox.Text = string.IsNullOrEmpty(c.PrivacyHotkey) ? "Not set" : c.PrivacyHotkey;

        if (!calEnabled)
        {
            _hotkeyDescTb.Text = "Works while Calendar is on.";
        }
        else if (string.IsNullOrEmpty(c.PrivacyHotkey))
        {
            _hotkeyDescTb.Text = "No shortcut. Click the box and press a key combination.";
        }
        else if (module?.HotkeyFailed == true)
        {
            _hotkeyDescTb.Text = "That shortcut is used by another app. Choose a different one.";
        }
        else
        {
            _hotkeyDescTb.Text = "Click the box and press a key combination to change it";
        }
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
                or nameof(SettingsService.EnableToasts) or nameof(SettingsService.ToastDoNotDisturb))
            {
                Dispatcher.BeginInvoke(OnSettingsReload);
            }
        };
        SettingsService.Instance.PropertyChanged += _settingsHandler;

        if (CalendarModule is { } cal)
        {
            _calendarStatusHandler = (_, _) => Dispatcher.BeginInvoke(RefreshHotkeyStatus);
            cal.StatusChanged += _calendarStatusHandler;
        }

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
            _privacySwitch.IsChecked = SettingsService.Instance.Calendar.PrivacyMode;
            _toastsSwitch.IsChecked = SettingsService.Instance.EnableToasts;
            _dndSwitch.IsChecked = SettingsService.Instance.ToastDoNotDisturb;
            RefreshHotkeyStatus();
            RefreshStorageStatus();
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

        if (_calendarStatusHandler != null && CalendarModule is { } cal)
        {
            cal.StatusChanged -= _calendarStatusHandler;
            _calendarStatusHandler = null;
        }

        if (_scrobblerStatusHandler != null && ScrobblerModule is { } scrobbler)
        {
            scrobbler.StatusChanged -= _scrobblerStatusHandler;
            _scrobblerStatusHandler = null;
        }
    }
}
