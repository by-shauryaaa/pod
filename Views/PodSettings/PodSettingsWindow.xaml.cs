using System;

using System.ComponentModel;

using System.Windows;

using System.Windows.Input;

using System.Windows.Media;

using Microsoft.Win32;

using AgyPet.Config;

using AgyPet.Install;

using AgyPet.Modules;

using AgyPet.Modules.Calendar;

using AgyPet.Modules.SystemMod;
using AgyPet.Modules.Downloads;

using AgyPet.Modules.Music;

using AgyPet.Modules.Pomodoro;

using AgyPet.Modules.Screenshots;

using AgyPet.Modules.Scrobbler;

using AgyPet.Native;

using AgyPet.State;

using AgyPet.Utils;

using AgyPet.Views.PodSettings.Pages;



namespace AgyPet.Views.PodSettings;



public static class DemoControl

{

    public static void StopAll()

    {

        MainWindow.Instance?.StopDemoCycle();

        PetStateManager.Instance.ResetToReady();

        (ModuleRegistry.Get(CalendarModule.ModuleId) as CalendarModule)?.StopDemo();

        (ModuleRegistry.Get(PomodoroModule.ModuleId) as PomodoroModule)?.StopDemo();

        (ModuleRegistry.Get(DownloadsModule.ModuleId) as DownloadsModule)?.StopDemo();

        (ModuleRegistry.Get(ScreenshotsModule.ModuleId) as ScreenshotsModule)?.StopDemo();

        (ModuleRegistry.Get(MusicModule.ModuleId) as MusicModule)?.StopDemo();

        (ModuleRegistry.Get(SystemModule.ModuleId) as SystemModule)?.StopDemo();

        (ModuleRegistry.Get(ScrobblerModule.ModuleId) as ScrobblerModule)?.StopDemo();

    }

}



public partial class PodSettingsWindow : Window

{

    private SettingsPage? _currentPage;

    private readonly UserPreferenceChangedEventHandler _userPrefChangedHandler;

    private readonly PropertyChangedEventHandler _settingsChangedHandler;

    private bool _disposed;



    public SettingsPage? CurrentPage => _currentPage;



    public PodSettingsWindow()

    {

        InitializeComponent();



        ApplyTheme();



        Sidebar.Navigated += id => NavigateTo(id);
        Sidebar.NavigatedWithAnchor += (id, anchor) => NavigateTo(id, anchor);



        PreviewKeyDown += (s, e) =>

        {

            if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)

            {

                Sidebar.SearchBox.Focus();

                Sidebar.SearchBox.SelectAll();

                e.Handled = true;

            }

            else if (e.Key == Key.W && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)

            {

                Close();

                e.Handled = true;

            }

        };



        _userPrefChangedHandler = (s, e) =>

        {

            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)

            {

                Dispatcher.InvokeAsync(ApplyTheme);

            }

        };

        SystemEvents.UserPreferenceChanged += _userPrefChangedHandler;



        _settingsChangedHandler = (s, e) =>

        {

            Dispatcher.InvokeAsync(() =>

            {

                if (_disposed) return;

                if (e.PropertyName == nameof(SettingsService.Theme))

                {

                    ApplyTheme();

                }

                Sidebar.UpdateModStates();

                // Developer mode unlocks Calendar, so its page and Overview tile swap between the full and the "Soon" version.
                // On Dictation's page it adds the testing section.
                if (e.PropertyName == nameof(SettingsService.DeveloperMode) && _currentPage?.Id is "calendar" or "overview" or "dictation") { NavigateTo(_currentPage.Id); return; }
                _currentPage?.OnSettingsChanged(e.PropertyName);

            });

        };

        SettingsService.Instance.PropertyChanged += _settingsChangedHandler;



        NavigateTo("overview");

    }



    protected override void OnSourceInitialized(EventArgs e)

    {

        base.OnSourceInitialized(e);

        ApplyTheme();

    }



    public void ApplyTheme()

    {

        bool dark = ThemeHelper.IsDarkTheme();

        PodSettingsTheme.Apply(Resources, dark);

        Color caption = PodSettingsTheme.GetColor("Ps.Frame", dark);

        Color border = PodSettingsTheme.GetColor("Ps.FrameBorder", dark);

        DwmWindowTheme.Apply(this, dark, caption, border);

    }



    public static (string PageId, string? Anchor) NormalizePageId(string? targetPage)

    {

        if (string.IsNullOrWhiteSpace(targetPage)) return ("overview", null);

        string clean = targetPage.Trim().ToLowerInvariant();

        return clean switch

        {

            "general" or "modules" or "overview" => ("overview", null),

            "appearance" or "pod" => ("pod", null),

            "aod" => ("aod", null),
            "edgelight" or "edge light" or "light" => ("edgelight", null),
            "festive" or "snow" => ("festive", null),

            "calendar" => ("calendar", null),

            "music" => ("music", null),

            "scrobbler" => ("music", "lastfm"),

            "pomodoro" => ("pomodoro", null),

            "screenshots" => ("screenshots", null),

            "downloads" => ("downloads", null),

            "dictation" => ("dictation", null),

            "system" => ("system", null),

            // Wi-Fi sign-in used to have its own page.
            "captiveportal" or "wifi" => ("system", "wifi"),

            "weather" => ("weather", null),

            "antigravity" => ("antigravity", null),

            "privacy" => ("privacy", null),

            "about" or "demo" => ("about", null),

            _ => ("overview", null)

        };

    }



    public void NavigateTo(string targetPage, string? anchor = null)

    {

        var (pageId, defaultAnchor) = NormalizePageId(targetPage);

        string? activeAnchor = anchor ?? defaultAnchor;



        _currentPage?.Dispose();

        _currentPage = CreatePage(pageId);

        MainPane.Child = _currentPage;



        _currentPage.Load();

        Sidebar.SelectPage(pageId);



        if (!string.IsNullOrEmpty(activeAnchor))

        {

            Dispatcher.InvokeAsync(() => _currentPage?.ScrollTo(activeAnchor), System.Windows.Threading.DispatcherPriority.Loaded);

        }

    }



        private SettingsPage CreatePage(string pageId) => pageId switch
    {
        "overview" => new OverviewPage(id => NavigateTo(id)),
        "aod" => new AodPage(id => NavigateTo(id)),
        "pod" => new PodTrayPage(id => NavigateTo(id)),
        "edgelight" => new EdgeLightPage(),
        "festive" => new FestivePage(),
        "calendar" => SettingsService.Instance.CalendarAvailable ? new CalendarPage((id, anchor) => NavigateTo(id, anchor)) : new CalendarSoonPage(),
        "music" => new MusicPage(id => NavigateTo(id)),
        "pomodoro" => new PomodoroPage(id => NavigateTo(id)),
        "screenshots" => new ScreenshotsPage(id => NavigateTo(id)),
        "downloads" => new DownloadsPage(id => NavigateTo(id)),
        "dictation" => new DictationPage(),
        "system" => new SystemPage(),
        "weather" => new WeatherPage(id => NavigateTo(id)),
        "antigravity" => new AntigravityPage(id => NavigateTo(id)),
        "privacy" => new PrivacyPage(id => NavigateTo(id)),
        "about" => new AboutPage(id => NavigateTo(id)),
        _ => new OverviewPage(id => NavigateTo(id))
    };



    protected override void OnClosed(EventArgs e)

    {

        base.OnClosed(e);

        _disposed = true;

        SystemEvents.UserPreferenceChanged -= _userPrefChangedHandler;

        SettingsService.Instance.PropertyChanged -= _settingsChangedHandler;

        _currentPage?.Dispose();

        _currentPage = null;

    }

}

