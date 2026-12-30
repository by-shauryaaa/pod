using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Music;
using AgyPet.Modules.Scrobbler;
using AgyPet.Modules.Scrobbler.LastFm;

namespace AgyPet.Views.PodSettings.Pages;

public sealed class MusicPage : SettingsPage
{
    public override string Id => "music";

    private readonly Action<string> _navigate;
    private readonly StackPanel _mainStack;
    private readonly CheckBox _enableSwitch;

    // Card settings
    private static readonly (int Seconds, string Label)[] PausedHideChoices =
    {
        (10, "10 seconds"),
        (30, "30 seconds"),
        (120, "2 minutes"),
        (0, "Never")
    };

    // Apps section
    private Border _appsCard = null!;
    private CheckBox _coloursSwitch = null!;
    private CheckBox _transitionSwitch = null!;
    private ComboBox _hideSelect = null!;
    private CheckBox? _boostSwitch;
    private Border? _boostLevel;
    private TextBlock? _boostNote;
    private string? _boostDevice;
    // The Last.fm card is rebuilt only when its state changes, so typing in it survives status updates.
    private string? _lastFmBuiltFor;
    private string _lastFmMessage = "";
    private TextBlock _musicStatusTb = null!;

    // Last.fm section
    private StackPanel _scrobblerSection = null!;
    private Border _scrobblerCard = null!;
    private TextBox _apiKeyTb = null!;
    private PasswordBox _apiSecretPb = null!;
    private TextBlock _secretNoteTb = null!;
    private System.Windows.Controls.Button _connectScrobblerBtn = null!;
    private TextBlock _scrobblerMessageTb = null!;
    private TextBlock _scrobblerStatusTb = null!;
    private CancellationTokenSource? _scrobblerConnectCts;

    // Preview section
    private StackPanel? _previewSection;

    private EventHandler? _musicStatusHandler;
    private EventHandler? _scrobblerStatusHandler;
    private bool _loading;

    private static MusicModule? MusicModule => ModuleRegistry.Get(MusicModule.ModuleId) as MusicModule;
    private static ScrobblerModule? ScrobblerModule => ModuleRegistry.Get(ScrobblerModule.ModuleId) as ScrobblerModule;

    public MusicPage(Action<string> navigate)
    {
        _navigate = navigate;

        var modInfo = new ModInfo(
            "music",
            "Music",
            "What's playing in any app that shows up in Windows media controls.",
            ModColors.Music,
            SettingsIcons.Music);

        _enableSwitch = (CheckBox)SettingsUi.Switch(SettingsService.Instance.MusicEnabled, on =>
        {
            if (_loading) return;
            SettingsService.Instance.MusicEnabled = on;
        }, "Enable Music");

        var (root, body) = SettingsUi.ModPage(modInfo, _enableSwitch);
        _mainStack = body;
        Content = root;

        BuildCardSection();
        BuildBoostSection();
        BuildMiniSection();
        BuildAppsSection();
        BuildLastFmSection();
        BuildPrivacySection();
        BuildPreviewStatesSection();

        RefreshMusicApps();
        RefreshBoost();
        RefreshLastFmSection();
    }

    private void BuildCardSection()
    {
        var s = SettingsService.Instance;

        _coloursSwitch = SettingsUi.Switch(s.Music.UseArtColours, on =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateMusic(m => m.UseArtColours = on);
        }, "Use album colours");
        var coloursRow = SettingsUi.Row(
            "Use album colours",
            "Tint the card from the art; off keeps it light blue",
            _coloursSwitch);

        _transitionSwitch = SettingsUi.Switch(s.Music.ShowTransition, on =>
        {
            if (_loading) return;
            SettingsService.Instance.UpdateMusic(m => m.ShowTransition = on);
        }, "Animate song changes");
        var transRow = SettingsUi.Row(
            "Animate song changes",
            "Show the new song in its own circle, then slide it in",
            _transitionSwitch);

        _hideSelect = SettingsUi.Select(
            PausedHideChoices,
            s.Music.PausedHideSeconds,
            val =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateMusic(m => m.PausedHideSeconds = val);
            },
            "Hide paused music after");

        var hideRow = SettingsUi.Row(
            "Hide paused music after",
            "Comes back when playback resumes; hovering keeps it",
            _hideSelect);

        var card = SettingsUi.Card(coloursRow, transRow, hideRow);
        var medSec = SettingsUi.Section("CARD", card); medSec.Tag = "media"; _mainStack.Children.Add(medSec);
    }

    private void BuildBoostSection()
    {
        if (!MusicModule.BoostSupported) return;
        _boostSwitch = SettingsUi.Switch(false, on =>
        {
            if (!_loading && _boostDevice != null) MusicModule?.SetBoost(_boostDevice, on);
        }, "Volume boost");
        _boostNote = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        _boostNote.TextWrapping = TextWrapping.Wrap;
        _boostLevel = SettingsUi.Segmented(new[] { (BoostLevel.Low, "Low"), (BoostLevel.Medium, "Medium"), (BoostLevel.High, "High") },
            SettingsService.Instance.Music.BoostLevel, level =>
            {
                if (!_loading) SettingsService.Instance.UpdateMusic(m => m.BoostLevel = level);
            }, "Boost level");
        var card = SettingsUi.Card(
            SettingsUi.Row("Volume boost", _boostNote, _boostSwitch),
            SettingsUi.Row("Boost level", "The same for every output. High can sound squashed in loud songs", _boostLevel));
        var section = SettingsUi.Section("VOLUME", card); section.Tag = "boost"; _mainStack.Children.Add(section);
    }

    private void RefreshBoost()
    {
        if (_boostSwitch == null || _boostNote == null || _boostLevel == null) return;
        var output = MusicModule?.BoostOutput();
        _boostDevice = output?.Id;
        _boostSwitch.IsEnabled = output != null;
        _boostSwitch.IsChecked = output?.On == true;
        _boostNote.Text = output is not { } o ? "Connect speakers or headphones first"
            : o.Problem is { } problem ? $"{o.Name}: {char.ToLowerInvariant(problem[0])}{problem[1..]}"
            : $"Makes your music app louder than 100 % on {o.Name}. Each output remembers its own setting";
        SettingsUi.UpdateSegmented(_boostLevel, SettingsService.Instance.Music.BoostLevel);
    }

    private void BuildMiniSection()
    {
        var miniRow = SettingsUi.MiniRow("music.resume");
        if (miniRow != null)
        {
            var card = SettingsUi.Card(miniRow);
            _mainStack.Children.Add(SettingsUi.Section("MINI", card));
        }
    }

    private void BuildAppsSection()
    {
        var note = SettingsUi.Note("Apps that showed media since pod started.");
        _appsCard = SettingsUi.Card();

        _musicStatusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        _musicStatusTb.Margin = new Thickness(0, 8, 0, 0);

        var section = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
        section.Children.Add(SettingsUi.CreateTextBlock("APPS", 12, FontWeights.SemiBold, "Ps.TextSecondary"));
        section.Children.Add(note);
        section.Children.Add(_appsCard);
        section.Children.Add(_musicStatusTb);

        _mainStack.Children.Add(section);
    }

    private void RefreshMusicApps()
    {
        var musicIgnored = SettingsService.Instance.Music.IgnoredApps;
        var scrobblerIgnored = SettingsService.Instance.Scrobbler.IgnoredApps;

        var seenMusic = MusicModule?.SeenApps ?? Array.Empty<string>();
        var seenScrobbler = ScrobblerModule?.SeenApps ?? Array.Empty<string>();

        var allApps = seenMusic
            .Concat(seenScrobbler)
            .Concat(musicIgnored)
            .Concat(scrobblerIgnored)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(GetAppTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var rows = new List<UIElement>();

        if (allApps.Count == 0)
        {
            var empty = SettingsUi.Note("No apps yet. Play something, then come back here.");
            empty.Margin = new Thickness(16, 14, 16, 14);
            rows.Add(empty);
        }
        else
        {
            bool isScrobblerConnected = ScrobblerModule?.IsConnected == true;

            foreach (var app in allApps)
            {
                string title = GetAppTitle(app);
                string desc = "App ID: " + app;

                // 28 × 28 chip with first two letters
                string initials = title.Length >= 2 ? title.Substring(0, 2).ToUpperInvariant() : title.ToUpperInvariant();
                var chip = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(8),
                    VerticalAlignment = VerticalAlignment.Center
                };
                chip.SetResourceReference(Border.BackgroundProperty, "Ps.ChipBg");
                var chipTb = SettingsUi.CreateTextBlock(initials, 12, FontWeights.Bold, "Ps.Text");
                chipTb.HorizontalAlignment = HorizontalAlignment.Center;
                chipTb.VerticalAlignment = VerticalAlignment.Center;
                chip.Child = chipTb;

                // Trailing controls
                var podLabel = SettingsUi.CreateTextBlock("Pod", 12, FontWeights.Medium, "Ps.TextSecondary");
                podLabel.VerticalAlignment = VerticalAlignment.Center;

                bool showPod = !musicIgnored.Contains(app, StringComparer.OrdinalIgnoreCase);
                string curApp = app;
                var podSwitch = SettingsUi.Switch(showPod, on =>
                {
                    SettingsService.Instance.UpdateMusic(m =>
                    {
                        m.IgnoredApps.RemoveAll(a => string.Equals(a, curApp, StringComparison.OrdinalIgnoreCase));
                        if (!on) m.IgnoredApps.Add(curApp);
                    });
                }, $"Show {title} in pod");

                var scrobbleLabel = SettingsUi.CreateTextBlock("Scrobble", 12, FontWeights.Medium, "Ps.TextSecondary");
                scrobbleLabel.VerticalAlignment = VerticalAlignment.Center;
                scrobbleLabel.Margin = new Thickness(14, 0, 0, 0);

                bool showScrobble = !scrobblerIgnored.Contains(app, StringComparer.OrdinalIgnoreCase);
                var scrobbleSwitch = SettingsUi.Switch(showScrobble, on =>
                {
                    SettingsService.Instance.UpdateScrobbler(s =>
                    {
                        s.IgnoredApps.RemoveAll(a => string.Equals(a, curApp, StringComparison.OrdinalIgnoreCase));
                        if (!on) s.IgnoredApps.Add(curApp);
                    });
                }, $"Scrobble {title}");

                if (!isScrobblerConnected)
                {
                    scrobbleSwitch.IsEnabled = false;
                    scrobbleSwitch.ToolTip = "Connect Last.fm first";
                    ToolTipService.SetShowOnDisabled(scrobbleSwitch, true);
                }

                var row = SettingsUi.Row(chip, title, desc, podLabel, podSwitch, scrobbleLabel, scrobbleSwitch);
                rows.Add(row);
            }
        }

        var newCard = SettingsUi.Card(rows.ToArray());
        var inner = newCard.Child;
        newCard.Child = null;
        _appsCard.Child = inner;
        _appsCard.CornerRadius = newCard.CornerRadius;
        _appsCard.SetResourceReference(Border.BackgroundProperty, "Ps.Card");
        _appsCard.SetResourceReference(Border.BorderBrushProperty, "Ps.CardBorder");
        _appsCard.BorderThickness = newCard.BorderThickness;

        var m = MusicModule;
        _musicStatusTb.Text = m == null ? "Unavailable" : m.IsDemo ? "Showing a demo state"
            : !SettingsService.Instance.MusicEnabled ? "Turn on Music to see what's playing." : m.Status;
    }

    private static string GetAppTitle(string appId)
    {
        string name = MusicModule?.AppTitle(appId) ?? MusicModule.AppName(appId);
        return string.Equals(name, "Media", StringComparison.OrdinalIgnoreCase) ? "Unnamed app" : name;
    }

    private void BuildLastFmSection()
    {
        _scrobblerSection = new StackPanel { Margin = new Thickness(0, 0, 0, 18), Tag = "lastfm" };

        var headerTb = SettingsUi.CreateTextBlock("LAST.FM SCROBBLING", 12, FontWeights.SemiBold, "Ps.TextSecondary");
        headerTb.Margin = new Thickness(0, 0, 0, 8);
        _scrobblerSection.Children.Add(headerTb);

        _scrobblerCard = SettingsUi.Card();
        _scrobblerSection.Children.Add(_scrobblerCard);

        _scrobblerStatusTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.TextSecondary");
        _scrobblerStatusTb.Margin = new Thickness(0, 8, 0, 0);
        _scrobblerSection.Children.Add(_scrobblerStatusTb);

        var privacyNote = SettingsUi.Note(
            "Song titles, artists and albums go to Last.fm while scrobbling is on. "
            + "No passwords or personal data are stored: pod holds an API key and session token in Windows Credential Manager.");
        privacyNote.Margin = new Thickness(0, 4, 0, 0);
        _scrobblerSection.Children.Add(privacyNote);

        _mainStack.Children.Add(_scrobblerSection);
    }

    private void RefreshLastFmSection()
    {
        var module = ScrobblerModule;
        bool connected = module?.IsConnected == true && module.State != ScrobblerState.ReconnectNeeded && module.State != ScrobblerState.CheckKey;
        bool waiting = _scrobblerConnectCts != null;
        string builtFor = waiting ? "waiting" : connected ? $"connected:{module?.Username}" : $"setup:{module?.State}";
        _scrobblerStatusTb.Text = module == null ? "Unavailable" : module.Status;
        if (builtFor == _lastFmBuiltFor) return;
        _lastFmBuiltFor = builtFor;
        var rows = new List<UIElement>();

        // 28 × 28 red "fm" chip
        var fmChip = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromRgb(0xD5, 0x10, 0x07)),
            VerticalAlignment = VerticalAlignment.Center
        };
        var fmTb = SettingsUi.CreateTextBlock("fm", 12, FontWeights.Bold, "Ps.Text");
        fmTb.Foreground = Brushes.White;
        fmTb.HorizontalAlignment = HorizontalAlignment.Center;
        fmTb.VerticalAlignment = VerticalAlignment.Center;
        fmChip.Child = fmTb;

        if (waiting)
        {
            var cancelBtn = SettingsUi.Button("Cancel", CancelScrobblerConnect);
            var waitingRow = SettingsUi.Row(
                fmChip,
                "Last.fm",
                "Waiting for you to approve pod in the browser…",
                cancelBtn);
            rows.Add(waitingRow);
        }
        else if (connected)
        {
            string username = module?.Username ?? "";
            var disconnectBtn = SettingsUi.Button("Disconnect", () => DisconnectScrobbler(false));
            var scrobblerSwitch = SettingsUi.Switch(SettingsService.Instance.ScrobblerEnabled, on =>
            {
                if (_loading) return;
                SettingsService.Instance.ScrobblerEnabled = on;
            }, "Scrobbler enabled");

            var connRow = SettingsUi.Row(
                fmChip,
                $"Connected as @{username}",
                "Title, artist, album and length go to Last.fm after half the song or 4 minutes",
                disconnectBtn,
                scrobblerSwitch);
            rows.Add(connRow);

            var forgetBtn = SettingsUi.ButtonDanger("Forget", () => DisconnectScrobbler(true));
            var forgetRow = SettingsUi.Row(
                null,
                "Forget the key",
                "Disconnect and remove the saved API key and secret",
                forgetBtn);
            rows.Add(forgetRow);

            var revokeNote = SettingsUi.Note("You can also revoke pod's access in your Last.fm account settings at any time.");
            revokeNote.Margin = new Thickness(16, 8, 16, 12);
            rows.Add(revokeNote);
        }
        else
        {
            // Setup state
            var createAccBtn = SettingsUi.Button("Create API account", () => OpenExternal("https://www.last.fm/api/account/create"));
            var introRow = SettingsUi.Row(
                fmChip,
                "Last.fm",
                "1. Create your own Last.fm API account. Name it anything (e.g. \"pod on my PC\").",
                createAccBtn);
            rows.Add(introRow);

            var setupBlock = new StackPanel { Margin = new Thickness(16, 8, 16, 16) };

            var pasteNote = SettingsUi.Note("2. Paste the API key and Shared secret from Last.fm:");
            setupBlock.Children.Add(pasteNote);

            var keyLabel = SettingsUi.CreateTextBlock("API key", 12, FontWeights.SemiBold, "Ps.TextSecondary");
            keyLabel.Margin = new Thickness(0, 4, 0, 4);
            setupBlock.Children.Add(keyLabel);

            _apiKeyTb = new TextBox();
            _apiKeyTb.SetResourceReference(TextBox.StyleProperty, "PsTextBox");
            if (module?.SavedApp is { } savedApp && string.IsNullOrWhiteSpace(_apiKeyTb.Text))
            {
                _apiKeyTb.Text = savedApp.ApiKey;
            }
            setupBlock.Children.Add(_apiKeyTb);

            var secretLabel = SettingsUi.CreateTextBlock("Shared secret", 12, FontWeights.SemiBold, "Ps.TextSecondary");
            secretLabel.Margin = new Thickness(0, 8, 0, 4);
            setupBlock.Children.Add(secretLabel);

            _apiSecretPb = new PasswordBox();
            _apiSecretPb.SetResourceReference(PasswordBox.StyleProperty, "PsPasswordBox");
            setupBlock.Children.Add(_apiSecretPb);

            _secretNoteTb = SettingsUi.Note("Leave blank to keep the saved secret for this key.");
            _secretNoteTb.Visibility = (module?.SavedApp != null) ? Visibility.Visible : Visibility.Collapsed;
            _secretNoteTb.Margin = new Thickness(0, 4, 0, 8);
            setupBlock.Children.Add(_secretNoteTb);

            string connectLabel = module?.State == ScrobblerState.ReconnectNeeded ? "Reconnect to Last.fm" : "Connect to Last.fm";
            _connectScrobblerBtn = SettingsUi.ButtonPrimary(connectLabel, ConnectScrobbler);
            _connectScrobblerBtn.HorizontalAlignment = HorizontalAlignment.Left;
            _connectScrobblerBtn.Margin = new Thickness(0, 4, 0, 0);
            setupBlock.Children.Add(_connectScrobblerBtn);

            _scrobblerMessageTb = SettingsUi.CreateTextBlock("", 12, FontWeights.Medium, "Ps.Danger");
            _scrobblerMessageTb.Margin = new Thickness(0, 8, 0, 0);
            _scrobblerMessageTb.TextWrapping = TextWrapping.Wrap;
            ShowMessage(_scrobblerMessageTb, _lastFmMessage);
            setupBlock.Children.Add(_scrobblerMessageTb);

            rows.Add(setupBlock);
        }

        var scrobbledFlashRow = SettingsUi.Row(
            "Show \"Scrobbled\" in the pod",
            "A two-second card with the song title after each one",
            SettingsUi.Switch(SettingsService.Instance.Scrobbler.ShowFlash, on =>
            {
                if (_loading) return;
                SettingsService.Instance.UpdateScrobbler(sc => sc.ShowFlash = on);
            }, "Show Scrobbled in the pod"));
        rows.Add(scrobbledFlashRow);

        var newCard = SettingsUi.Card(rows.ToArray());
        var inner = newCard.Child;
        newCard.Child = null;
        _scrobblerCard.Child = inner;
        _scrobblerCard.CornerRadius = newCard.CornerRadius;
        _scrobblerCard.SetResourceReference(Border.BackgroundProperty, "Ps.Card");
        _scrobblerCard.SetResourceReference(Border.BorderBrushProperty, "Ps.CardBorder");
        _scrobblerCard.BorderThickness = newCard.BorderThickness;
    }

    private async void ConnectScrobbler()
    {
        var module = ScrobblerModule;
        if (module == null || _scrobblerConnectCts != null) return;

        string key = _apiKeyTb.Text.Trim();
        string secret = _apiSecretPb.Password.Trim();

        if (secret.Length == 0 && module.SavedApp is { } saved && string.Equals(saved.ApiKey, key, StringComparison.OrdinalIgnoreCase))
        {
            secret = saved.Secret;
        }

        if (LastFmCredentials.Validate(key, secret) is { } problem)
        {
            SetLastFmMessage(problem);
            return;
        }
        SetLastFmMessage("");
        _scrobblerConnectCts = new CancellationTokenSource();
        RefreshLastFmSection();

        LastFmAuthResult result;
        try
        {
            result = await module.ConnectAsync(new LastFmApp { ApiKey = key, Secret = secret }, _scrobblerConnectCts.Token);
        }
        finally
        {
            _scrobblerConnectCts.Dispose();
            _scrobblerConnectCts = null;
        }

        _apiSecretPb.Clear();
        if (result.Success && !SettingsService.Instance.ScrobblerEnabled)
        {
            SettingsService.Instance.ScrobblerEnabled = true;
        }

        SetLastFmMessage(result.Success ? "" : LastFmAuth.Describe(result.Error));
        RefreshLastFmSection();
        RefreshMusicApps();
    }

    private void CancelScrobblerConnect()
    {
        _scrobblerConnectCts?.Cancel();
    }

    private void DisconnectScrobbler(bool forgetKey)
    {
        ScrobblerModule?.Disconnect(forgetKey);
        if (forgetKey && _apiKeyTb != null) _apiKeyTb.Clear();
        if (_apiSecretPb != null) _apiSecretPb.Clear();
        SetLastFmMessage("");
        RefreshLastFmSection();
        RefreshMusicApps();
    }

    private void BuildPrivacySection()
    {
        var privacyText = SettingsUi.Note(
            "Song details, album art, the output device and its volume are read from Windows and stay on this device; nothing is saved. "
            + "Privacy mode can hide the song and artist: choose it in Privacy & data.");
        var card = SettingsUi.Card(SettingsUi.Row("Privacy", privacyText));
        var musPrivSec = SettingsUi.Section("PRIVACY", card); musPrivSec.Tag = "privacy"; _mainStack.Children.Add(musPrivSec);
    }

    private void BuildPreviewStatesSection()
    {
        if (!SettingsService.Instance.DeveloperMode) return;

        var items = new (string Label, Action Action)[]
        {
            ("Playing", () => MusicModule?.ShowDemo(MusicDemoKind.Playing)),
            ("Playing (no album)", () => MusicModule?.ShowDemo(MusicDemoKind.PlayingNoAlbum)),
            ("Paused", () => MusicModule?.ShowDemo(MusicDemoKind.Paused)),
            ("No art", () => MusicModule?.ShowDemo(MusicDemoKind.NoArt)),
            ("Next", () => MusicModule?.ShowDemo(MusicDemoKind.Next)),
            ("Transition", () => MusicModule?.ShowDemo(MusicDemoKind.Transition)),
            ("Expanded", () => MusicModule?.ShowDemo(MusicDemoKind.Expanded)),
            ("Expanded (low volume)", () => MusicModule?.ShowDemo(MusicDemoKind.ExpandedLowVolume)),
            ("Expanded (muted)", () => MusicModule?.ShowDemo(MusicDemoKind.ExpandedMuted)),
            ("Expanded (two sources)", () => MusicModule?.ShowDemo(MusicDemoKind.ExpandedTwoSources)),
            ("Live stream", () => MusicModule?.ShowDemo(MusicDemoKind.LiveStream)),
            ("Long text", () => MusicModule?.ShowDemo(MusicDemoKind.LongText)),
            ("Mini (resume)", () => MusicModule?.ShowDemo(MusicDemoKind.MiniResume)),
            ("Mini (open app)", () => MusicModule?.ShowDemo(MusicDemoKind.MiniOpenApp)),
            ("Scrobbled flash", () => ScrobblerModule?.ShowDemo("Hoppípolla", "Sigur Rós")),
            ("Scrobbled long title", () => ScrobblerModule?.ShowDemo("A Very Long Song Title That Cannot Possibly Fit In The Card", "Artist"))
        };

        _previewSection = SettingsUi.PreviewStates(items);
        _mainStack.Children.Add(_previewSection);
    }

    public override void Load()
    {
        if (MusicModule is { } m)
        {
            _musicStatusHandler = (_, _) => Dispatcher.BeginInvoke(() => { RefreshMusicApps(); RefreshBoost(); });
            m.StatusChanged += _musicStatusHandler;
        }

        if (ScrobblerModule is { } s)
        {
            _scrobblerStatusHandler = (_, _) => Dispatcher.BeginInvoke(RefreshLastFmSection);
            s.StatusChanged += _scrobblerStatusHandler;
        }
    }

    private void OnSettingsReload()
    {
        _loading = true;
        _enableSwitch.IsChecked = SettingsService.Instance.MusicEnabled;
        _coloursSwitch.IsChecked = SettingsService.Instance.Music.UseArtColours;
        _transitionSwitch.IsChecked = SettingsService.Instance.Music.ShowTransition;
        SettingsUi.UpdateSelect(_hideSelect, SettingsService.Instance.Music.PausedHideSeconds);
        if (SettingsService.Instance.DeveloperMode && _previewSection == null)
        {
            BuildPreviewStatesSection();
        }
        else if (!SettingsService.Instance.DeveloperMode && _previewSection != null)
        {
            _mainStack.Children.Remove(_previewSection);
            _previewSection = null;
        }

        RefreshMusicApps();
        RefreshBoost();
        RefreshLastFmSection();
        _loading = false;
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is nameof(SettingsService.Music) or nameof(SettingsService.MusicEnabled)
            or nameof(SettingsService.Scrobbler) or nameof(SettingsService.ScrobblerEnabled)
            or nameof(SettingsService.DeveloperMode) or null or "")
        {
            OnSettingsReload();
        }
    }

    public override void Dispose()
    {
        if (_musicStatusHandler != null && MusicModule is { } m) m.StatusChanged -= _musicStatusHandler;
        if (_scrobblerStatusHandler != null && ScrobblerModule is { } s) s.StatusChanged -= _scrobblerStatusHandler;
        _scrobblerConnectCts?.Cancel();
    }

    private void SetLastFmMessage(string text)
    {
        _lastFmMessage = text;
        ShowMessage(_scrobblerMessageTb, text);
    }

    private static void ShowMessage(TextBlock? target, string text)
    {
        if (target == null) return;
        target.Text = text;
        target.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static void OpenExternal(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
    }
}
