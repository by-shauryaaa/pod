using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Scrobbler;
using AgyPet.Modules.Scrobbler.LastFm;

namespace AgyPet.Views;

// Scrobbler page (plan §3.6, §5.9). Rows reuse the Downloads page's label, button and toggle-card helpers.
public partial class SettingsWindow
{
    public const string LastFmCreateAccountUrl = "https://www.last.fm/api/account/create";

    private readonly StackPanel _scrobblerPage = new() { Visibility = Visibility.Collapsed };
    private readonly CheckBox _scrobblerModuleSwitch = new(), _scrobblerEnable = new();
    private readonly StackPanel _scrobblerSetup = new(), _scrobblerConnected = new(), _scrobblerWaiting = new(), _scrobblerApps = new();
    private readonly TextBox _scrobblerKey = new() { FontSize = 12, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 8) };
    private readonly PasswordBox _scrobblerSecret = new() { FontSize = 12, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _scrobblerMessage = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed },
        _scrobblerAccount = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, FontWeight = FontWeights.SemiBold },
        _scrobblerStatus = new() { TextWrapping = TextWrapping.Wrap },
        _scrobblerSecretNote = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private Button? _scrobblerConnect;
    private CancellationTokenSource? _scrobblerConnectCts;
    private PropertyChangedEventHandler? _scrobblerSettingsHandler;
    private EventHandler? _scrobblerStatusHandler;
    private bool _scrobblerLoading;
    private static ScrobblerModule? ScrobblerModule => ModuleRegistry.Get(Modules.Scrobbler.ScrobblerModule.ModuleId) as ScrobblerModule;

    // Exposed for the UI test.
    public TextBox ScrobblerKeyBox => _scrobblerKey;
    public PasswordBox ScrobblerSecretBox => _scrobblerSecret;
    public string ScrobblerMessage => _scrobblerMessage.Visibility == Visibility.Visible ? _scrobblerMessage.Text : "";
    public bool ScrobblerShowsConnected => _scrobblerConnected.Visibility == Visibility.Visible;
    public void ScrobblerConnectClick() => ConnectScrobbler();

    private static TextBlock ScrobblerNote(string text)
    {
        var note = DownloadsLabel(text);
        note.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
        return note;
    }

    private static Border ScrobblerCard(UIElement content)
    {
        var card = new Border { Child = content };
        card.SetResourceReference(StyleProperty, "SettingCardBorderStyle");
        return card;
    }

    private void InitializeScrobblerPage()
    {
        var moduleCard = DownloadsSetting("Scrobbler", "Scrobbles what Windows media controls play to Last.fm", _scrobblerModuleSwitch,
            () => SettingsService.Instance.ScrobblerEnabled = _scrobblerModuleSwitch.IsChecked == true);
        var moduleGrid = (Grid)moduleCard.Child;
        moduleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var gear = DownloadsButton("⚙", () => NavigateTo("scrobbler")); gear.Width = 32; gear.Height = 30;
        gear.ToolTip = "Scrobbler module settings"; gear.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(gear, 2); moduleGrid.Children.Add(gear);
        PageModules.Children.Insert(PageModules.Children.Count - 1, moduleCard);
        ((Panel)PagePomodoroModule.Parent).Children.Add(_scrobblerPage);

        var back = DownloadsButton("← Back to Modules", () => NavigateTo("modules"));
        back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 0, 0, 12); _scrobblerPage.Children.Add(back);
        var heading = DownloadsLabel("Scrobbler Module", true); heading.FontSize = 20; heading.Margin = new Thickness(0, 0, 0, 4);
        _scrobblerPage.Children.Add(heading);
        var brief = DownloadsLabel("Scrobbles what plays in the Windows media controls to your Last.fm account. A song counts once you've listened to half of it "
            + "or 4 minutes, whichever comes first, and only if it's longer than 30 seconds. A small card shows \"Scrobbled\" for 2 seconds after each one.");
        brief.Margin = new Thickness(0, 0, 0, 16); _scrobblerPage.Children.Add(brief);

        _scrobblerPage.Children.Add(DownloadsSetting("Enable Scrobbler", "Scrobble while agPod is running", _scrobblerEnable,
            () => SettingsService.Instance.ScrobblerEnabled = _scrobblerEnable.IsChecked == true));

        // Last.fm account: setup (key, secret, Connect), waiting for approval, or connected.
        var account = new StackPanel();
        account.Children.Add(DownloadsLabel("Last.fm account", true));

        var step = ScrobblerNote("1. Create your own Last.fm API account. Name it anything, for example Pod, and leave the callback URL empty.");
        step.Margin = new Thickness(0, 4, 0, 6); _scrobblerSetup.Children.Add(step);
        var create = DownloadsButton("Create API account", () => OpenExternal(LastFmCreateAccountUrl));
        create.HorizontalAlignment = HorizontalAlignment.Left; create.Margin = new Thickness(0, 0, 0, 10);
        System.Windows.Automation.AutomationProperties.SetName(create, "Create a Last.fm API account in the browser");
        _scrobblerSetup.Children.Add(create);
        var step2 = ScrobblerNote("2. Paste the API key and shared secret it shows, then connect and approve agPod on last.fm.");
        step2.Margin = new Thickness(0, 0, 0, 6); _scrobblerSetup.Children.Add(step2);
        _scrobblerSetup.Children.Add(DownloadsLabel("API key", true));
        System.Windows.Automation.AutomationProperties.SetName(_scrobblerKey, "Last.fm API key");
        _scrobblerSetup.Children.Add(_scrobblerKey);
        _scrobblerSetup.Children.Add(DownloadsLabel("Shared secret", true));
        System.Windows.Automation.AutomationProperties.SetName(_scrobblerSecret, "Last.fm shared secret");
        _scrobblerSetup.Children.Add(_scrobblerSecret);
        _scrobblerSecretNote.Text = "Leave the shared secret empty to use the one already saved.";
        _scrobblerSecretNote.FontSize = 11; _scrobblerSecretNote.Margin = new Thickness(0, -4, 0, 8);
        _scrobblerSecretNote.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
        _scrobblerSetup.Children.Add(_scrobblerSecretNote);
        _scrobblerConnect = DownloadsButton("Connect to Last.fm", ConnectScrobbler);
        _scrobblerConnect.SetResourceReference(StyleProperty, "SettingsAccentBtnStyle");
        _scrobblerConnect.HorizontalAlignment = HorizontalAlignment.Left;
        _scrobblerSetup.Children.Add(_scrobblerConnect);
        account.Children.Add(_scrobblerSetup);

        _scrobblerWaiting.Visibility = Visibility.Collapsed;
        var waiting = ScrobblerNote("Waiting for you to approve agPod in the browser…");
        waiting.Margin = new Thickness(0, 4, 0, 6); _scrobblerWaiting.Children.Add(waiting);
        var cancel = DownloadsButton("Cancel", () => _scrobblerConnectCts?.Cancel());
        cancel.HorizontalAlignment = HorizontalAlignment.Left; _scrobblerWaiting.Children.Add(cancel);
        account.Children.Add(_scrobblerWaiting);

        _scrobblerConnected.Visibility = Visibility.Collapsed;
        _scrobblerAccount.Margin = new Thickness(0, 4, 0, 8);
        _scrobblerAccount.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextPrimary");
        _scrobblerConnected.Children.Add(_scrobblerAccount);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var disconnect = DownloadsButton("Disconnect", () => DisconnectScrobbler(false)); disconnect.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(disconnect);
        buttons.Children.Add(DownloadsButton("Disconnect and forget the key", () => DisconnectScrobbler(true)));
        _scrobblerConnected.Children.Add(buttons);
        var revoke = ScrobblerNote("To remove agPod's access completely, also revoke it on last.fm under Settings → Applications.");
        revoke.Margin = new Thickness(0, 8, 0, 0); _scrobblerConnected.Children.Add(revoke);
        account.Children.Add(_scrobblerConnected);

        _scrobblerMessage.FontSize = 11; _scrobblerMessage.Margin = new Thickness(0, 8, 0, 0);
        _scrobblerMessage.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextPrimary");
        account.Children.Add(_scrobblerMessage);
        _scrobblerPage.Children.Add(ScrobblerCard(account));

        var appsTitle = DownloadsLabel("Apps", true); appsTitle.Margin = new Thickness(0, 16, 0, 2); _scrobblerPage.Children.Add(appsTitle);
        var appsBrief = ScrobblerNote("Apps that showed media since agPod started. Turn one off to stop scrobbling it. Browser videos are only scrobbled "
            + "when the site reports an album or the title reads \"Artist - Song\".");
        appsBrief.Margin = new Thickness(0, 0, 0, 6); _scrobblerPage.Children.Add(appsBrief);
        _scrobblerPage.Children.Add(_scrobblerApps);

        _scrobblerStatus.FontSize = 11; _scrobblerStatus.Margin = new Thickness(0, 12, 0, 0);
        _scrobblerStatus.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
        _scrobblerPage.Children.Add(_scrobblerStatus);
        var privacy = ScrobblerNote("When connected, the title, artist, album and duration of songs you listen to are sent to Last.fm under your account. "
            + "The API key, shared secret and session stay in Windows Credential Manager. Plays that can't be sent are retried twice, then dropped; nothing is saved to disk.");
        privacy.Margin = new Thickness(0, 4, 0, 0); _scrobblerPage.Children.Add(privacy);

        _scrobblerSettingsHandler = (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsService.Scrobbler) or nameof(SettingsService.ScrobblerEnabled)) Dispatcher.BeginInvoke(LoadScrobblerSettings);
        };
        SettingsService.Instance.PropertyChanged += _scrobblerSettingsHandler;
        if (ScrobblerModule is { } module)
        {
            _scrobblerStatusHandler = (_, _) => { if (_scrobblerPage.Visibility == Visibility.Visible) Dispatcher.BeginInvoke(RefreshScrobblerStatus); };
            module.StatusChanged += _scrobblerStatusHandler;
        }

        var demosTitle = DownloadsLabel("Scrobbler States", true); demosTitle.Margin = new Thickness(0, 16, 0, 6); PageDemo.Children.Add(demosTitle);
        var demos = new WrapPanel { Margin = new Thickness(-3) };
        foreach (var (label, title, artist) in new[] { ("Flash", "Hoppípolla", "Sigur Rós"), ("Long title", "A Very Long Song Title That Cannot Possibly Fit In The Card", "Artist") })
        {
            var button = DownloadsButton(label, () => ScrobblerModule?.ShowDemo(title, artist));
            button.Width = 158; button.Margin = new Thickness(3); demos.Children.Add(button);
        }
        PageDemo.Children.Add(demos);
    }

    private void LoadScrobblerSettings()
    {
        _scrobblerLoading = true;
        var s = SettingsService.Instance;
        _scrobblerModuleSwitch.IsChecked = _scrobblerEnable.IsChecked = s.ScrobblerEnabled;
        RefreshScrobblerStatus();
        _scrobblerLoading = false;
    }

    private void RefreshScrobblerStatus()
    {
        var module = ScrobblerModule;
        bool connected = module?.IsConnected == true && module.State != ScrobblerState.ReconnectNeeded && module.State != ScrobblerState.CheckKey;
        bool waiting = _scrobblerConnectCts != null;
        _scrobblerWaiting.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        _scrobblerSetup.Visibility = !waiting && !connected ? Visibility.Visible : Visibility.Collapsed;
        _scrobblerConnected.Visibility = !waiting && connected ? Visibility.Visible : Visibility.Collapsed;
        _scrobblerAccount.Text = $"Connected as @{module?.Username}";
        var saved = module?.SavedApp;
        if (saved != null && string.IsNullOrWhiteSpace(_scrobblerKey.Text)) _scrobblerKey.Text = saved.ApiKey;
        _scrobblerSecretNote.Visibility = saved != null ? Visibility.Visible : Visibility.Collapsed;
        if (_scrobblerConnect != null)
            _scrobblerConnect.Content = module?.State == ScrobblerState.ReconnectNeeded ? "Reconnect to Last.fm" : "Connect to Last.fm";
        _scrobblerStatus.Text = module == null ? "Unavailable" : module.Status;
        RefreshScrobblerApps();
    }

    // One row per app seen this session or already ignored; the toggle means "scrobble it".
    private void RefreshScrobblerApps()
    {
        var ignored = SettingsService.Instance.Scrobbler.IgnoredApps;
        var apps = (ScrobblerModule?.SeenApps ?? Array.Empty<string>()).Concat(ignored).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => Modules.Music.MusicModule.AppName(a), StringComparer.OrdinalIgnoreCase).ToList();
        _scrobblerApps.Children.Clear();
        if (apps.Count == 0) _scrobblerApps.Children.Add(ScrobblerNote("No apps yet. Connect, play something, then come back here."));
        foreach (string app in apps)
        {
            string name = Modules.Music.MusicModule.AppName(app);
            var toggle = new CheckBox { IsChecked = !ignored.Contains(app, StringComparer.OrdinalIgnoreCase) };
            _scrobblerApps.Children.Add(DownloadsSetting(name == "Media" ? "Unnamed app" : name, "App ID: " + app, toggle, () =>
            {
                if (_scrobblerLoading) return;
                bool scrobble = toggle.IsChecked == true;
                SettingsService.Instance.UpdateScrobbler(s =>
                {
                    s.IgnoredApps.RemoveAll(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase));
                    if (!scrobble) s.IgnoredApps.Add(app);
                });
            }));
        }
    }

    private async void ConnectScrobbler()
    {
        var module = ScrobblerModule;
        if (module == null || _scrobblerConnectCts != null) return;
        string key = _scrobblerKey.Text.Trim(), secret = _scrobblerSecret.Password.Trim();
        // An empty secret box reuses the saved secret for the same key.
        if (secret.Length == 0 && module.SavedApp is { } saved && string.Equals(saved.ApiKey, key, StringComparison.OrdinalIgnoreCase)) secret = saved.Secret;
        if (LastFmCredentials.Validate(key, secret) is { } problem) { ShowMessage(_scrobblerMessage, problem); return; }
        ShowMessage(_scrobblerMessage, "");
        _scrobblerConnectCts = new CancellationTokenSource();
        RefreshScrobblerStatus();
        LastFmAuthResult result;
        try { result = await module.ConnectAsync(new LastFmApp { ApiKey = key, Secret = secret }, _scrobblerConnectCts.Token); }
        finally { _scrobblerConnectCts.Dispose(); _scrobblerConnectCts = null; }
        _scrobblerSecret.Clear();
        if (result.Success && !SettingsService.Instance.ScrobblerEnabled) SettingsService.Instance.ScrobblerEnabled = true;
        ShowMessage(_scrobblerMessage, result.Success ? "" : LastFmAuth.Describe(result.Error));
        RefreshScrobblerStatus();
    }

    private void DisconnectScrobbler(bool forgetKey)
    {
        ScrobblerModule?.Disconnect(forgetKey);
        if (forgetKey) _scrobblerKey.Clear();
        _scrobblerSecret.Clear();
        ShowMessage(_scrobblerMessage, "");
        RefreshScrobblerStatus();
    }

    private void DisposeScrobblerPage()
    {
        _scrobblerConnectCts?.Cancel();
        if (_scrobblerSettingsHandler != null) SettingsService.Instance.PropertyChanged -= _scrobblerSettingsHandler;
        if (_scrobblerStatusHandler != null && ScrobblerModule is { } module) module.StatusChanged -= _scrobblerStatusHandler;
    }
}
