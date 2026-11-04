using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Music;

namespace AgyPet.Views;

// Music page (plan §5.9). Rows reuse the Downloads page's label, button and toggle-card helpers.
public partial class SettingsWindow
{
    private readonly StackPanel _musicPage = new() { Visibility = Visibility.Collapsed };
    private readonly CheckBox _musicModuleSwitch = new(), _musicEnable = new(), _musicColours = new(), _musicTransition = new();
    private readonly ComboBox _musicPausedHide = new() { Width = 140, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _musicApps = new();
    private readonly TextBlock _musicStatus = new() { TextWrapping = TextWrapping.Wrap };
    private PropertyChangedEventHandler? _musicSettingsHandler;
    private EventHandler? _musicStatusHandler;
    private bool _musicLoading;
    private static MusicModule? MusicModule => ModuleRegistry.Get(Modules.Music.MusicModule.ModuleId) as MusicModule;
    private static readonly (int Seconds, string Label)[] MusicPausedHideChoices = { (10, "10 seconds"), (30, "30 seconds"), (120, "2 minutes"), (0, "Never") };

    private void InitializeMusicPage()
    {
        var moduleCard = DownloadsSetting("Music", "Now playing from Windows media controls", _musicModuleSwitch,
            () => SettingsService.Instance.MusicEnabled = _musicModuleSwitch.IsChecked == true);
        var moduleGrid = (Grid)moduleCard.Child;
        moduleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var gear = DownloadsButton("⚙", () => NavigateTo("music")); gear.Width = 32; gear.Height = 30;
        gear.ToolTip = "Music module settings"; gear.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(gear, 2); moduleGrid.Children.Add(gear);
        PageModules.Children.Insert(PageModules.Children.Count - 1, moduleCard);
        ((Panel)PagePomodoroModule.Parent).Children.Add(_musicPage);

        var back = DownloadsButton("← Back to Modules", () => NavigateTo("modules"));
        back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 0, 12); _musicPage.Children.Add(back);
        var heading = DownloadsLabel("Music Module", true); heading.FontSize = 20; heading.Margin = new Thickness(0, 0, 0, 4);
        _musicPage.Children.Add(heading);
        var brief = DownloadsLabel("Shows what is playing in any app that appears in the Windows media controls: Spotify, browsers, Apple Music and more. "
            + "Hover the card for playback controls. Windows doesn't say what plays next, so the next song appears as it starts.");
        brief.Margin = new Thickness(0, 0, 0, 16); _musicPage.Children.Add(brief);

        _musicPage.Children.Add(DownloadsSetting("Enable Music", "Show the playing song in the pod", _musicEnable,
            () => SettingsService.Instance.MusicEnabled = _musicEnable.IsChecked == true));
        _musicPage.Children.Add(DownloadsSetting("Use album colours", "Tint the card from the album art; off uses light blue", _musicColours,
            () => SettingsService.Instance.UpdateMusic(m => m.UseArtColours = _musicColours.IsChecked == true)));
        _musicPage.Children.Add(DownloadsSetting("Animate song changes", "Show the new song in its own circle, then slide it in", _musicTransition,
            () => SettingsService.Instance.UpdateMusic(m => m.ShowTransition = _musicTransition.IsChecked == true)));

        foreach (var (_, label) in MusicPausedHideChoices) _musicPausedHide.Items.Add(new ComboBoxItem { Content = label });
        _musicPausedHide.SelectionChanged += (_, _) =>
        {
            if (_musicLoading || _musicPausedHide.SelectedIndex < 0) return;
            int seconds = MusicPausedHideChoices[_musicPausedHide.SelectedIndex].Seconds;
            SettingsService.Instance.UpdateMusic(m => m.PausedHideSeconds = seconds);
        };
        System.Windows.Automation.AutomationProperties.SetName(_musicPausedHide, "Hide paused media after");
        var pausedGrid = new Grid(); pausedGrid.ColumnDefinitions.Add(new ColumnDefinition());
        pausedGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var pausedCopy = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        pausedCopy.Children.Add(DownloadsLabel("Hide paused media after", true));
        pausedCopy.Children.Add(DownloadsLabel("Hovering keeps it; it returns when playback resumes"));
        Grid.SetColumn(_musicPausedHide, 1); pausedGrid.Children.Add(pausedCopy); pausedGrid.Children.Add(_musicPausedHide);
        var pausedCard = new Border { Child = pausedGrid }; pausedCard.SetResourceReference(StyleProperty, "SettingCardBorderStyle");
        _musicPage.Children.Add(pausedCard);

        var appsTitle = DownloadsLabel("Apps", true); appsTitle.Margin = new Thickness(0, 16, 0, 2); _musicPage.Children.Add(appsTitle);
        var appsBrief = DownloadsLabel("Apps that showed media since agPod started. Turn one off to keep it out of the pod, for example a browser playing videos.");
        appsBrief.Margin = new Thickness(0, 0, 0, 6); _musicPage.Children.Add(appsBrief);
        _musicPage.Children.Add(_musicApps);

        _musicStatus.FontSize = 11; _musicStatus.Margin = new Thickness(0, 12, 0, 0);
        _musicStatus.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
        _musicPage.Children.Add(_musicStatus);
        var privacy = DownloadsLabel("Song details, album art, the output device and its volume are read from Windows and stay on this device; nothing is saved. "
            + "Privacy mode doesn't hide music.");
        privacy.Margin = new Thickness(0, 4, 0, 0); privacy.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
        _musicPage.Children.Add(privacy);
        var hints = DownloadsLabel("Scroll over the volume bar in the expanded card to change the volume of the device it plays on. Turn on the Music mini in Settings → AOD.");
        hints.Margin = new Thickness(0, 4, 0, 0); hints.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
        _musicPage.Children.Add(hints);

        _musicSettingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Music) or nameof(SettingsService.MusicEnabled)) Dispatcher.BeginInvoke(LoadMusicSettings);
        };
        SettingsService.Instance.PropertyChanged += _musicSettingsHandler;
        if (MusicModule is { } module)
        {
            _musicStatusHandler = (_, _) => { if (_musicPage.Visibility == Visibility.Visible) Dispatcher.BeginInvoke(RefreshMusicApps); };
            module.StatusChanged += _musicStatusHandler;
        }

        var demosTitle = DownloadsLabel("Music States", true); demosTitle.Margin = new Thickness(0, 16, 0, 6); PageDemo.Children.Add(demosTitle);
        var demos = new WrapPanel { Margin = new Thickness(-3) };
        foreach (var kind in Enum.GetValues<MusicDemoKind>())
        {
            var button = DownloadsButton(kind.ToString(), () => MusicModule?.ShowDemo(kind));
            button.Width = 158; button.Margin = new Thickness(3); demos.Children.Add(button);
        }
        PageDemo.Children.Add(demos);
    }

    private void LoadMusicSettings()
    {
        _musicLoading = true;
        var s = SettingsService.Instance;
        _musicModuleSwitch.IsChecked = _musicEnable.IsChecked = s.MusicEnabled;
        _musicColours.IsChecked = s.Music.UseArtColours;
        _musicTransition.IsChecked = s.Music.ShowTransition;
        _musicPausedHide.SelectedIndex = Math.Max(0, Array.FindIndex(MusicPausedHideChoices, c => c.Seconds == s.Music.PausedHideSeconds));
        RefreshMusicApps();
        _musicLoading = false;
    }

    // One row per app seen this session or already ignored; the toggle means "show in the pod".
    private void RefreshMusicApps()
    {
        var ignored = SettingsService.Instance.Music.IgnoredApps;
        var apps = (MusicModule?.SeenApps ?? Array.Empty<string>()).Concat(ignored).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(AppTitle, StringComparer.OrdinalIgnoreCase).ToList();
        _musicApps.Children.Clear();
        if (apps.Count == 0)
        {
            var empty = DownloadsLabel("No apps yet. Play something, then come back here.");
            empty.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
            _musicApps.Children.Add(empty);
        }
        foreach (string app in apps)
        {
            string name = AppTitle(app);
            var toggle = new CheckBox { IsChecked = !ignored.Contains(app, StringComparer.OrdinalIgnoreCase) };
            _musicApps.Children.Add(DownloadsSetting(name == "Media" ? "Unnamed app" : name, "App ID: " + app, toggle, () =>
            {
                bool show = toggle.IsChecked == true;
                SettingsService.Instance.UpdateMusic(m =>
                {
                    m.IgnoredApps.RemoveAll(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase));
                    if (!show) m.IgnoredApps.Add(app);
                });
            }));
        }
        var module = MusicModule;
        _musicStatus.Text = module == null ? "Unavailable" : module.IsDemo ? "Showing a demo state" : module.Status;
    }

    private static string AppTitle(string appId) => MusicModule?.AppTitle(appId) ?? Modules.Music.MusicModule.AppName(appId);

    private void DisposeMusicPage()
    {
        if (_musicSettingsHandler != null) SettingsService.Instance.PropertyChanged -= _musicSettingsHandler;
        if (_musicStatusHandler != null && MusicModule is { } module) module.StatusChanged -= _musicStatusHandler;
    }
}
