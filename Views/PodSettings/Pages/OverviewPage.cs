using System;

using System.Collections.Generic;

using System.Linq;

using System.Windows;

using System.Windows.Automation;

using System.Windows.Controls;

using System.Windows.Media;

using System.Windows.Shapes;

using AgyPet.Config;

using AgyPet.Controls;

using AgyPet.Install;

using AgyPet.Modules;

using AgyPet.Modules.Calendar;

using AgyPet.Modules.CaptivePortal;

using AgyPet.Modules.Downloads;

using AgyPet.Modules.Minis;

using AgyPet.Modules.Music;

using AgyPet.Modules.Pomodoro;

using AgyPet.Modules.Screenshots;

using AgyPet.Utils;



namespace AgyPet.Views.PodSettings.Pages;



public sealed class OverviewPage : SettingsPage

{

    private static FontFamily GeistFont
    {
        get
        {
            if (Application.Current != null && Application.Current.TryFindResource("Geist") is FontFamily ff)
            {
                return ff;
            }
            return new FontFamily("Geist, Segoe UI");
        }
    }



    public override string Id => "overview";



    private readonly Action<string> _navigate;

    private readonly StackPanel _mainStack;

    private Border _previewStrip = null!;

    private StackPanel _previewMinisRow = null!;

    private TextBlock _previewCaption = null!;

    private readonly List<IMiniProvider> _subscribedProviders = new();



    private readonly List<(string ModId, Button Tile, CheckBox? Switch, TextBlock StatusTb, Func<bool> IsOn, Action<bool> Toggle, Func<string> GetStatus)> _tiles = new();



    private EventHandler? _calendarStatusHandler;

    private EventHandler? _musicStatusHandler;

    private EventHandler? _pomodoroStatusHandler;

    private EventHandler? _screenshotsStatusHandler;
    private EventHandler? _dictationStatusHandler;

    private EventHandler? _downloadsStatusHandler;

    private EventHandler? _captivePortalStatusHandler;



    public OverviewPage(Action<string> navigate)

    {

        _navigate = navigate;

        _mainStack = SettingsUi.Page("Overview", "Turn mods on and off. Each mod's page has the rest.");

        Content = _mainStack;



        BuildPreviewStrip();

        BuildModsSection();

        BuildQuickSettingsSection();

    }



    private void BuildPreviewStrip()

    {

        _previewStrip = new Border

        {

            Height = 96,

            CornerRadius = new CornerRadius(16),

            Background = new SolidColorBrush(Color.FromRgb(0x22, 0x30, 0x4A)),

            Padding = new Thickness(0, 10, 0, 0),

            Margin = new Thickness(0, 0, 0, 18)

        };



        var stack = new StackPanel

        {

            HorizontalAlignment = HorizontalAlignment.Center,

            VerticalAlignment = VerticalAlignment.Center

        };



        var shell = new Border

        {

            CornerRadius = new CornerRadius(18),

            Background = Brushes.Black,

            Padding = new Thickness(5),

            HorizontalAlignment = HorizontalAlignment.Center

        };



        _previewMinisRow = new StackPanel { Orientation = Orientation.Horizontal };

        shell.Child = _previewMinisRow;

        stack.Children.Add(shell);



        _previewCaption = new TextBlock

        {

            FontSize = 12,

            FontWeight = FontWeights.Medium,

            FontFamily = GeistFont,

            Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD3, 0xE6)),

            HorizontalAlignment = HorizontalAlignment.Center,

            Margin = new Thickness(0, 10, 0, 0)

        };

        stack.Children.Add(_previewCaption);



        _previewStrip.Child = stack;

        _mainStack.Children.Add(_previewStrip);

    }



    private void RefreshPreviewStrip()

    {

        foreach (var p in _subscribedProviders)

        {

            p.MiniPresentationChanged -= OnMiniPresentationChanged;

        }

        _subscribedProviders.Clear();

        _previewMinisRow.Children.Clear();



        var shell = _previewMinisRow.Parent as Border;



        if (!SettingsService.Instance.AodEnabled)

        {

            if (shell != null) shell.Visibility = Visibility.Collapsed;

            _previewCaption.Text = "The always-on display is off.";

            return;

        }



        var enabledMinis = MiniRegistry.Enabled(SettingsService.Instance.Aod);

        if (enabledMinis.Count == 0)

        {

            if (shell != null) shell.Visibility = Visibility.Collapsed;

            _previewCaption.Text = "No minis are on.";

            return;

        }



        if (shell != null) shell.Visibility = Visibility.Visible;

        _previewCaption.Text = "Live preview: what the pod shows when nothing is happening";



        for (int i = 0; i < enabledMinis.Count; i++)

        {

            var p = enabledMinis[i];

            _subscribedProviders.Add(p);

            p.MiniPresentationChanged += OnMiniPresentationChanged;



            var view = new MiniView(p);

            view.Apply(p.MiniPresentation);

            view.IsHitTestVisible = false;

            if (i > 0) view.Margin = new Thickness(5, 0, 0, 0);

            _previewMinisRow.Children.Add(view);

        }

    }



    private void OnMiniPresentationChanged(object? sender, EventArgs e)

    {

        Dispatcher.InvokeAsync(RefreshPreviewStrip);

    }



    private void BuildModsSection()

    {

        var sectionStack = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };

        var header = SettingsUi.CreateTextBlock("MODS", 12, FontWeights.SemiBold, "Ps.TextSecondary");

        header.Margin = new Thickness(0, 0, 0, 8);

        sectionStack.Children.Add(header);



        var grid = new Grid();

        for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });



        var modDefs = new (string ModId, string Title, Geometry Icon, Color Color, Func<bool> IsOn, Action<bool> Toggle, Func<string> GetStatus)[]

        {

            ("calendar", "Calendar", SettingsIcons.Calendar, ModColors.Calendar,

                () => SettingsService.Instance.CalendarActive,

                on => SettingsService.Instance.CalendarEnabled = on,

                GetCalendarStatus),



            ("music", "Music", SettingsIcons.Music, ModColors.Music,

                () => SettingsService.Instance.MusicEnabled,

                on => SettingsService.Instance.MusicEnabled = on,

                GetMusicStatus),



            ("pomodoro", "Pomodoro", SettingsIcons.Pomodoro, ModColors.Pomodoro,

                () => SettingsService.Instance.PomodoroEnabled,

                TogglePomodoro,

                GetPomodoroStatus),



            ("screenshots", "Screenshots", SettingsIcons.Screenshots, ModColors.Screenshots,

                () => SettingsService.Instance.ScreenshotsEnabled,

                on => SettingsService.Instance.ScreenshotsEnabled = on,

                GetScreenshotsStatus),



            ("downloads", "Downloads", SettingsIcons.Downloads, ModColors.Downloads,

                () => SettingsService.Instance.DownloadsEnabled,

                on => SettingsService.Instance.DownloadsEnabled = on,

                GetDownloadsStatus),

            ("dictation", "Dictation", SettingsIcons.Dictation, ModColors.Dictation,
                () => SettingsService.Instance.DictationActive,
                on => SettingsService.Instance.DictationEnabled = on,
                () => (ModuleRegistry.Get(AgyPet.Modules.Dictation.DictationModule.ModuleId) as AgyPet.Modules.Dictation.DictationModule)?.Status ?? "Off"),



            ("captiveportal", "Wi-Fi sign-in", SettingsIcons.Wifi, ModColors.Wifi,

                () => SettingsService.Instance.CaptivePortalEnabled,

                on => SettingsService.Instance.CaptivePortalEnabled = on,

                GetWifiStatus),



            ("weather", "Weather", SettingsIcons.Weather, ModColors.Weather,

                () => false,

                _ => { },

                () => "Coming soon"),



            ("antigravity", "Antigravity", SettingsIcons.Antigravity, ModColors.Antigravity,

                () => SettingsService.Instance.EnableAntigravity,

                on => SettingsService.Instance.EnableAntigravity = on,

                GetAntigravityStatus)

        };



        if (!SettingsService.Instance.DictationAvailable) modDefs = modDefs.Where(d => d.ModId != "dictation").ToArray();
        while (grid.RowDefinitions.Count * 4 < modDefs.Length) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < modDefs.Length; i++)

        {

            var def = modDefs[i];

            int r = i / 4;

            int c = i % 4;



            var tile = CreateModTile(def.ModId, def.Title, def.Icon, def.Color, def.IsOn, def.Toggle, def.GetStatus,
                isSoon: def.ModId == "weather" || (def.ModId == "calendar" && !SettingsService.Instance.CalendarAvailable));

            tile.Margin = new Thickness(c == 0 ? 0 : 4, r == 0 ? 0 : 8, c == 3 ? 0 : 4, 0);

            Grid.SetRow(tile, r);

            Grid.SetColumn(tile, c);

            grid.Children.Add(tile);

        }



        sectionStack.Children.Add(grid);

        _mainStack.Children.Add(sectionStack);

    }



    private Button CreateModTile(string modId, string title, Geometry icon, Color color, Func<bool> isOn, Action<bool> toggle, Func<string> getStatus, bool isSoon)

    {

        var btn = new Button

        {



            Tag = modId

        };

        AutomationProperties.SetName(btn, $"{title} mod");



        var tileGrid = new Grid();

        tileGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // top row (icon + switch)

        tileGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // gap

        tileGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // title

        tileGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // status



        // Top row

        var topRow = new Grid();

        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });



        var iconPath = new Path

        {

            Data = icon,

            Width = 22,

            Height = 22,

            Stretch = Stretch.Uniform,

            VerticalAlignment = VerticalAlignment.Center

        };

        Grid.SetColumn(iconPath, 0);

        topRow.Children.Add(iconPath);



        CheckBox? switchControl = null;

        if (!isSoon)

        {

            switchControl = new ClickableSwitch

            {

                IsChecked = isOn()

            };

            AutomationProperties.SetName(switchControl, $"Enable {title}");

            switchControl.Click += (_, e) =>

            {

                e.Handled = true;

                toggle(switchControl.IsChecked == true);

                RefreshTiles();

            };

            Grid.SetColumn(switchControl, 2);

            topRow.Children.Add(switchControl);

        }



        Grid.SetRow(topRow, 0);

        tileGrid.Children.Add(topRow);



        var titleTb = new TextBlock

        {

            Text = title,

            FontSize = 14,

            FontWeight = FontWeights.Bold,

            FontFamily = GeistFont,

            Margin = new Thickness(0, 12, 0, 2)

        };

        Grid.SetRow(titleTb, 2);

        tileGrid.Children.Add(titleTb);



        var statusTb = new TextBlock

        {

            Text = isSoon ? "Coming soon" : isOn() ? getStatus() : "Off",

            FontSize = 12,

            FontWeight = FontWeights.Medium,

            FontFamily = GeistFont,

            TextTrimming = TextTrimming.CharacterEllipsis

        };

        Grid.SetRow(statusTb, 3);

        tileGrid.Children.Add(statusTb);



        btn.SetResourceReference(Button.StyleProperty, "PsTile");
        btn.Content = tileGrid;

        btn.Click += (_, _) => _navigate(modId);



        if (isSoon)
        {
            // Greyed like an "Off" tile; RefreshTiles leaves it alone.
            btn.SetResourceReference(Button.BackgroundProperty, "Ps.Card");
            btn.SetResourceReference(Button.BorderBrushProperty, "Ps.CardBorder");
            btn.BorderThickness = new Thickness(1);
            if (btn.Content is Grid g) ApplyContentColor(g, null, isLightTrack: true, color);
            SettingsUi.Soon(btn);
        }



        _tiles.Add((modId, btn, switchControl, statusTb, isOn, toggle, getStatus));

        return btn;

    }



    private void RefreshTiles()

    {

        foreach (var t in _tiles)

        {

            bool on = t.IsOn();

            if (t.Switch != null)

            {

                t.Switch.IsChecked = on;

            }



            if (t.Switch == null) continue; // "Soon" tiles keep their greyed look and text



            var modColor = ModColorFor(t.ModId);



            if (on)

            {

                t.Tile.Background = new SolidColorBrush(modColor);

                t.Tile.BorderThickness = new Thickness(0);

                if (t.Tile.Content is Grid g)

                {

                    ApplyContentColor(g, Brushes.Black, isLightTrack: false, modColor);

                }

                t.StatusTb.Text = t.GetStatus();

            }

            else

            {

                t.Tile.SetResourceReference(Button.BackgroundProperty, "Ps.Card");

                t.Tile.SetResourceReference(Button.BorderBrushProperty, "Ps.CardBorder");

                t.Tile.BorderThickness = new Thickness(1);

                if (t.Tile.Content is Grid g)

                {

                    ApplyContentColor(g, null, isLightTrack: true, modColor);

                }

                t.StatusTb.Text = "Off";

            }

        }

    }



    private static Color ModColorFor(string modId) => ModColors.Get(modId);



    private static void ApplyContentColor(Grid tileGrid, Brush? foreground, bool isLightTrack, Color modColor)

    {

        // Top row icon and switch

        if (tileGrid.Children[0] is Grid topRow)

        {

            if (topRow.Children[0] is Path iconPath)

            {

                if (foreground != null) iconPath.Fill = foreground;

                else iconPath.SetResourceReference(Path.FillProperty, "Ps.Text");

            }

            if (topRow.Children.Count > 1 && topRow.Children[1] is CheckBox cb)

            {

                if (!isLightTrack)

                {

                    cb.SetResourceReference(CheckBox.StyleProperty, "PsSwitchOnColor");

                    var b = new SolidColorBrush(modColor);

                    b.Freeze();

                    cb.Tag = b;

                }

                else

                {

                    cb.SetResourceReference(CheckBox.StyleProperty, "PsSwitch");

                }

            }

        }



        // Title

        if (tileGrid.Children[1] is TextBlock titleTb)

        {

            if (foreground != null) titleTb.Foreground = foreground;

            else titleTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.Text");

        }



        // Status

        if (tileGrid.Children[2] is TextBlock statusTb)

        {

            if (foreground != null)

            {

                statusTb.Foreground = foreground;

                statusTb.Opacity = 0.75;

            }

            else

            {

                statusTb.SetResourceReference(TextBlock.ForegroundProperty, "Ps.TextSecondary");

                statusTb.Opacity = 0.75;

            }

        }

    }



    private void TogglePomodoro(bool enable)

    {

        var pomodoro = ModuleRegistry.Get(PomodoroModule.ModuleId) as PomodoroModule;

        if (!enable && pomodoro?.IsSessionActive == true)

        {

            var win = Window.GetWindow(this);

            var res = MessageBox.Show(win,

                "A Pomodoro focus session is currently running.\n\nTurn off the module and stop the session?",

                "Stop Pomodoro Session",

                MessageBoxButton.YesNo,

                MessageBoxImage.Question);



            if (res != MessageBoxResult.Yes)

            {

                RefreshTiles();

                return;

            }

            pomodoro.StopSession();

        }

        SettingsService.Instance.PomodoroEnabled = enable;

    }



    private static string GetCalendarStatus()

    {

        var cal = ModuleRegistry.Get(CalendarModule.ModuleId) as CalendarModule;

        if (cal == null) return "Off";

        if (!cal.HasClient) return "Set up Google access";

        var accounts = SettingsService.Instance.Calendar.Accounts;

        if (accounts.Count == 0) return "Connect an account";

        return $"{accounts.Count} account(s)";

    }



    private static string GetMusicStatus()

    {

        var m = ModuleRegistry.Get(MusicModule.ModuleId) as MusicModule;

        return m?.Status ?? "Off";

    }



    private static string GetPomodoroStatus()

    {

        var p = ModuleRegistry.Get(PomodoroModule.ModuleId) as PomodoroModule;

        if (p == null) return "Off";

        if (p.IsSessionActive) return p.BuildViewModel(false).Status;

        return $"Focus {SettingsService.Instance.Pomodoro.FocusMinutes} min";

    }



    private static string GetScreenshotsStatus()

    {

        var s = ModuleRegistry.Get(ScreenshotsModule.ModuleId) as ScreenshotsModule;

        return s?.Status ?? "Off";

    }



    private static string GetDownloadsStatus()

    {

        var d = ModuleRegistry.Get(DownloadsModule.ModuleId) as DownloadsModule;

        return d?.Status ?? "Off";

    }



    private static string GetWifiStatus()

    {

        var module = ModuleRegistry.Get(CaptivePortalModule.ModuleId) as CaptivePortalModule;

        if (module == null || !module.IsEnabled) return "Off";

        string net = module.NetworkName;

        return module.CurrentState switch

        {

            PortalState.SignInNeeded => $"{net} needs you to sign in",

            PortalState.SigningIn => $"Signing in to {net}…",

            PortalState.FindingPortal => $"Checking {net}…",

            PortalState.Connected or PortalState.Online => $"Online on {net}",

            _ => "Not connected"

        };

    }



    private static string GetAntigravityStatus()

    {

        return !AntigravityProbe.IsInstalled() ? "Not on this PC" : HookInstaller.IsInstalled() ? "Connected" : "Not connected";

    }



    private void BuildQuickSettingsSection()

    {

        var startupSwitch = SettingsUi.Switch(StartupRegistration.IsEnabled(), on =>

        {

            StartupRegistration.SetEnabled(on);

        }, "Launch at startup");



        var startupRow = SettingsUi.Row(

            "Launch at startup",

            "Start pod when you sign in to Windows",

            startupSwitch);



        var hotkeyText = SettingsService.Instance.PrivacyHotkey;

        if (string.IsNullOrWhiteSpace(hotkeyText)) hotkeyText = "No shortcut";



        var chipBorder = new Border

        {

            CornerRadius = new CornerRadius(6),

            Padding = new Thickness(7, 4, 7, 4),

            Margin = new Thickness(0, 0, 10, 0),

            VerticalAlignment = VerticalAlignment.Center

        };

        chipBorder.SetResourceReference(Border.BackgroundProperty, "Ps.ChipBg");

        var chipTb = SettingsUi.CreateTextBlock(hotkeyText, 11, FontWeights.SemiBold, "Ps.TextSecondary");

        chipBorder.Child = chipTb;



        var privacySwitch = SettingsUi.Switch(SettingsService.Instance.PrivacyMode, on =>

        {

            SettingsService.Instance.PrivacyMode = on;

        }, "Privacy mode");



        var privacyRow = SettingsUi.Row(

            "Privacy mode",

            "Hides titles, file names and previews, for screen sharing",

            chipBorder,

            privacySwitch);



        var quickCard = SettingsUi.Card(startupRow, privacyRow);

        var qs = SettingsUi.Section("QUICK SETTINGS", quickCard); qs.Tag = "mods"; _mainStack.Children.Add(qs);

    }



    public override void Load()

    {

        RefreshPreviewStrip();

        RefreshTiles();



        HookModuleEvents();

    }



    private void HookModuleEvents()

    {

        UnhookModuleEvents();



        if (ModuleRegistry.Get(CalendarModule.ModuleId) is CalendarModule cal)

        {

            _calendarStatusHandler = (_, _) => Dispatcher.InvokeAsync(RefreshTiles);

            cal.StatusChanged += _calendarStatusHandler;

        }

        if (ModuleRegistry.Get(MusicModule.ModuleId) is MusicModule music)

        {

            _musicStatusHandler = (_, _) => Dispatcher.InvokeAsync(RefreshTiles);

            music.StatusChanged += _musicStatusHandler;

        }

        if (ModuleRegistry.Get(PomodoroModule.ModuleId) is PomodoroModule pomo)

        {

            _pomodoroStatusHandler = (_, _) => Dispatcher.InvokeAsync(RefreshTiles);

            pomo.PresentationChanged += _pomodoroStatusHandler;

        }

        if (ModuleRegistry.Get(ScreenshotsModule.ModuleId) is ScreenshotsModule ss)

        {

            _screenshotsStatusHandler = (_, _) => Dispatcher.InvokeAsync(RefreshTiles);

            ss.StatusChanged += _screenshotsStatusHandler;

        }

        if (ModuleRegistry.Get(DownloadsModule.ModuleId) is DownloadsModule dl)

        {

            _downloadsStatusHandler = (_, _) => Dispatcher.InvokeAsync(RefreshTiles);

            dl.StatusChanged += _downloadsStatusHandler;

        }

        if (ModuleRegistry.Get(AgyPet.Modules.Dictation.DictationModule.ModuleId) is AgyPet.Modules.Dictation.DictationModule dictation)
        {
            _dictationStatusHandler = (_, _) => Dispatcher.InvokeAsync(RefreshTiles);
            dictation.StatusChanged += _dictationStatusHandler;
        }

        if (ModuleRegistry.Get(CaptivePortalModule.ModuleId) is CaptivePortalModule cp)

        {

            _captivePortalStatusHandler = (_, _) => Dispatcher.InvokeAsync(RefreshTiles);

            cp.StatusChanged += _captivePortalStatusHandler;

        }

    }



    private void UnhookModuleEvents()

    {

        if (_calendarStatusHandler != null && ModuleRegistry.Get(CalendarModule.ModuleId) is CalendarModule cal)

            cal.StatusChanged -= _calendarStatusHandler;

        if (_musicStatusHandler != null && ModuleRegistry.Get(MusicModule.ModuleId) is MusicModule music)

            music.StatusChanged -= _musicStatusHandler;

        if (_pomodoroStatusHandler != null && ModuleRegistry.Get(PomodoroModule.ModuleId) is PomodoroModule pomo)

            pomo.PresentationChanged -= _pomodoroStatusHandler;

        if (_screenshotsStatusHandler != null && ModuleRegistry.Get(ScreenshotsModule.ModuleId) is ScreenshotsModule ss)

            ss.StatusChanged -= _screenshotsStatusHandler;

        if (_downloadsStatusHandler != null && ModuleRegistry.Get(DownloadsModule.ModuleId) is DownloadsModule dl)

            dl.StatusChanged -= _downloadsStatusHandler;

        if (_captivePortalStatusHandler != null && ModuleRegistry.Get(CaptivePortalModule.ModuleId) is CaptivePortalModule cp)

            cp.StatusChanged -= _captivePortalStatusHandler;



        _calendarStatusHandler = null;

        _musicStatusHandler = null;

        _pomodoroStatusHandler = null;

        _screenshotsStatusHandler = null;

        _downloadsStatusHandler = null;

        if (_dictationStatusHandler != null && ModuleRegistry.Get(AgyPet.Modules.Dictation.DictationModule.ModuleId) is AgyPet.Modules.Dictation.DictationModule dictation)
            dictation.StatusChanged -= _dictationStatusHandler;
        _dictationStatusHandler = null;
        _captivePortalStatusHandler = null;

    }



    public override void OnSettingsChanged(string? propertyName)

    {

        RefreshPreviewStrip();

        RefreshTiles();

    }



    public override void Dispose()

    {

        UnhookModuleEvents();

        foreach (var p in _subscribedProviders)

        {

            p.MiniPresentationChanged -= OnMiniPresentationChanged;

        }

        _subscribedProviders.Clear();

    }

}

