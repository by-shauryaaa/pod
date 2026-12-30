using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Boost;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Minis;
using AgyPet.Modules.Scrobbler;
using AgyPet.Native;
using AgyPet.Utils;
using Microsoft.Win32;

namespace AgyPet.Modules.Music;

public sealed class MusicServices
{
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();
    public Func<TimeSpan> Clock { get; init; } = () => Monotonic.Elapsed;
    public Func<DateTimeOffset> WallClock { get; init; } = () => DateTimeOffset.Now;
    public Func<Dispatcher, Task<IMediaSource?>> CreateSource { get; init; } = async d => await GsmtcMediaSource.CreateAsync(d);
    // Brings the session's app to the front (app ID, song title).
    public Action<string, string> Activate { get; init; } = AppActivator.Activate;
    // Which audio-session processes belong to the app (app ID, song title); null when it can't be told.
    public Func<string, string, Func<string, string?, bool>?> ResolveAudioApp { get; init; } =
        (appId, title) => MediaAppMatch.ProcessFilter(appId, title, AppWindows.List());
    // The system volume and name of the device the app plays on; with no process filter, the default device.
    public Func<Func<string, string?, bool>?, AppAudio> ReadAudio { get; init; } = AppAudioVolume.Read;
    // The app's name as the Start menu shows it, else the AUMID heuristic.
    public Func<string, string> ResolveAppName { get; init; } = appId => AppDisplayNames.Lookup(appId) ?? MusicModule.AppName(appId);
    public Func<string, int, bool, bool> SetDeviceVolume { get; init; } = AppAudioVolume.SetDeviceVolume;
    public Func<IReadOnlyList<AudioOutput>> ListOutputs { get; init; } = AppAudioVolume.Outputs;
    // Makes an output the PC's default. Runs off the UI thread.
    public Func<string, bool> SwitchOutput { get; init; } = AppAudioVolume.SwitchTo;
    public Func<ScrobblerModule?> Scrobbler { get; init; } = () => ModuleRegistry.Get(ScrobblerModule.ModuleId) as ScrobblerModule;
    public Func<string, bool> LaunchApp { get; init; } = AppLauncher.LaunchApp;
    public Func<TimeSpan, Task> Delay { get; init; } = Task.Delay;
    public bool UseSystemEvents { get; init; } = true;
    internal Func<VolumeBoost> CreateBoost { get; init; } = () => new VolumeBoost();
}

public sealed partial class MusicModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle, IMiniSource
{
    public const string ModuleId = "music";
    // Surface without album art (or with album colours off), sampled from the design.
    public static readonly Color DefaultSurface = PodPalette.Sky;
    public MusicServices Services { get; private set; }
    private readonly NowPlayingTracker _tracker = new();
    private readonly AlbumArtLoader _art = new();
    private readonly MusicMini _musicMini;
    public IReadOnlyList<IMiniProvider> Minis => new IMiniProvider[] { _musicMini };
    public NowPlayingTracker Tracker => _tracker;
    private IMediaSource? _source;
    private DispatcherTimer? _timer;
    private Dispatcher? _dispatcher;
    private bool _started, _active, _hovered, _drawerOpen;
    // Someone is looking at the expanded card, here or in the drawer.
    private bool Watched => _hovered || _drawerOpen;
    private int _generation;
    private string? _lastSignature;
    private OutputVolume? _volume;
    private string? _device;
    private string? _deviceId;
    private string? _audioAppKey;
    private Func<string, string?, bool>? _audioApp;
    public OutputVolume? Volume => _volume;
    public string? Device => _device;
    // The swap from the split back to a single song slides the new art in. Only the first view applied after
    // it (the host's incoming cross-fade layer) gets the token, so the other layer never replays it.
    private int _slideToken;
    private bool _slidePending;
    private NowPlayingForm _lastForm = NowPlayingForm.Hidden;
    private string? _lastNextKey;
    public int Swaps => _slideToken;
    private static MusicSettings Settings => SettingsService.Instance.Music;

    public MusicModule(MusicServices? services = null)
    {
        Services = services ?? new MusicServices();
        _musicMini = new MusicMini(this);
    }
    public void UseServices(MusicServices services)
    { if (_started) throw new InvalidOperationException("Set services before Start."); Services = services; }
    public string Id => ModuleId;
    public string Name => "Music";
    public string Description => "Now playing from Windows media controls";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Large;
    public bool IsEnabled { get => SettingsService.Instance.MusicEnabled; set => SettingsService.Instance.MusicEnabled = value; }
    // A demo (Settings → Demo) overrides what the card shows without touching the live sessions.
    public NowPlayingState State => _demo ?? _tracker.State;
    // Apps that had a media session since the module started, for the ignore list in Settings.
    private readonly SortedSet<string> _seenApps = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyCollection<string> SeenApps => _seenApps;
    public bool IsTimerRunning => _timer?.IsEnabled == true;
    public string Status { get; private set; } = "Disabled";
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;
    public event EventHandler? StatusChanged;

    public void Start()
    {
        if (_started) return;
        _started = true;
        _dispatcher = Dispatcher.CurrentDispatcher;
        SettingsService.Instance.PropertyChanged += SettingsChanged;
        if (Services.UseSystemEvents) SystemEvents.PowerModeChanged += PowerChanged;
        StartBoost(); StartScrobbles();
        ApplySettings();
        if (IsEnabled) Activate();
    }

    public void Stop()
    {
        if (!_started) return;
        Deactivate(); StopDemo(); StopBoost(); StopScrobbles(); _started = false;
        SettingsService.Instance.PropertyChanged -= SettingsChanged;
        if (Services.UseSystemEvents) SystemEvents.PowerModeChanged -= PowerChanged;
    }

    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsService.PrivacyMode) or nameof(SettingsService.PrivacyHides))
        {
            _musicMini.NotifyChanged();
            Evaluate();
            return;
        }
        if (e.PropertyName is not (nameof(SettingsService.MusicEnabled) or nameof(SettingsService.Music) or nameof(SettingsService.AnimationMode))) return;
        ApplySettings();
        if (_started && IsEnabled && !_active) Activate();
        else if (!IsEnabled) { Deactivate(); StopDemo(); }
        PropertyChanged?.Invoke(this, new(nameof(IsEnabled)));
        _musicMini.NotifyChanged();
        Evaluate();
    }

    private void ApplySettings()
    {
        _tracker.PausedHide = Settings.PausedHideSeconds == 0 ? null : TimeSpan.FromSeconds(Settings.PausedHideSeconds);
        _tracker.ShowTransition = Settings.ShowTransition && PodMotion.Decorative;
        _tracker.SetIgnored(Settings.IgnoredApps);
    }

    // Sessions can go stale across sleep: rebuild the source on resume.
    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
            _dispatcher?.BeginInvoke(() => { if (_started && _active) { Deactivate(); Activate(); } });
    }

    private async void Activate()
    {
        _active = true;
        int generation = ++_generation;
        SetStatus("Starting");
        IMediaSource? source;
        try { source = await Services.CreateSource(_dispatcher ?? Dispatcher.CurrentDispatcher); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { source = null; }
        if (generation != _generation || !_active) { source?.Dispose(); return; }
        if (source == null) { SetStatus("Media sessions are unavailable"); return; }
        _source = source;
        _source.Changed += SourceChanged;
        SourceChanged(this, EventArgs.Empty);
    }

    private void Deactivate()
    {
        _active = _hovered = false;
        _generation++;
        if (_source != null) { _source.Changed -= SourceChanged; _source.Dispose(); _source = null; }
        _timer?.Stop();
        _tracker.Clear();
        _art.Clear();
        _volume = null; _device = null; _deviceId = null; _audioAppKey = null; _audioApp = null;
        _outputs = []; _news = null; _followDefault = false; _songAt = null; _sweepPending = false;
        _slidePending = false; _lastForm = NowPlayingForm.Hidden; _lastNextKey = null;
        SetStatus("Disabled");
        Publish(true);
    }

    private void SourceChanged(object? sender, EventArgs e)
    {
        if (_source == null) return;
        var now = Services.Clock();
        var state = _tracker.Update(_source.Sessions, _source.CurrentSessionId, now, Services.WallClock());
        if (state.Form == NowPlayingForm.Playing && !string.IsNullOrEmpty(state.AppId)
            && !Settings.IgnoredApps.Contains(state.AppId, StringComparer.OrdinalIgnoreCase)
            && state.AppId != Settings.LastAppId)
        {
            SettingsService.Instance.UpdateMusic(m => m.LastAppId = state.AppId);
        }
        foreach (var session in _source.Sessions) RequestArt(session);
        bool newApp = false;
        foreach (var session in _source.Sessions) newApp |= session.AppId.Length > 0 && _seenApps.Add(session.AppId);
        if (newApp) StatusChanged?.Invoke(this, EventArgs.Empty);
        SetStatus(state.Form == NowPlayingForm.Hidden ? "No media playing" : $"{AppTitle(state.AppId)} · {state.Form}");
        Publish(); Schedule();
    }

    // Art is decoded once per picture; a song counts as ready for its transition once its thumbnail is decoded
    // (or failed to decode). Without a thumbnail the tracker gives up waiting after 1.2 s.
    private async void RequestArt(MediaSessionSnapshot snapshot)
    {
        var task = _art.LoadAsync(snapshot);
        bool waited = !task.IsCompleted;
        int generation = _generation;
        await task;
        if (generation != _generation || !_active) return;
        if (_art.IsSuspect(snapshot.TrackKey)) RecheckArt(snapshot.SessionId, snapshot.TrackKey);
        else if (snapshot.OpenThumbnail != null) _tracker.ArtReady(snapshot.TrackKey, Services.Clock());
        if (waited) { Publish(); Schedule(); }
    }

    private static readonly double[] ArtRecheckSeconds = { 0.3, 0.7, 1.5, 3 };
    private readonly HashSet<string> _recheckingArt = new();

    // The song came with the previous song's cover. Apps usually follow up, but not all of them say so, so look
    // again a few times; if it never changes, the two songs simply share a cover.
    private async void RecheckArt(string sessionId, string trackKey)
    {
        if (!_recheckingArt.Add(trackKey)) return;
        try
        {
            int generation = _generation;
            bool StillWrong() => generation == _generation && _active && _source != null && _art.IsSuspect(trackKey)
                && _source.Sessions.Any(s => s.SessionId == sessionId && s.TrackKey == trackKey);
            foreach (double seconds in ArtRecheckSeconds)
            {
                await Services.Delay(TimeSpan.FromSeconds(seconds));
                if (!StillWrong()) return;
                _source!.Reread(sessionId);
            }
            await Services.Delay(TimeSpan.FromSeconds(1));
            if (!StillWrong()) return;
            _art.Accept(trackKey);
            _tracker.ArtReady(trackKey, Services.Clock());
            Publish(); Schedule();
        }
        finally { _recheckingArt.Remove(trackKey); }
    }

    // Privacy mode set to hide songs: no title, artist or album art, and the plain light-blue card.
    public bool IsPrivate => !IsDemo && PodPrivacy.Hides(PodPrivacy.Music);

    public AlbumArt ArtFor(string trackKey) =>
        _demoArt.TryGetValue(trackKey, out var demo) ? demo : IsPrivate ? new AlbumArt(null, null)
        : _art.TryGet(trackKey, out var art) ? art : new AlbumArt(null, null);

    public Color SurfaceFor(string trackKey)
    {
        var art = ArtFor(trackKey);
        var baseColor = Settings.UseArtColours && art.Image != null && art.Tint is { } tint ? tint : DefaultSurface;
        return ArtPalette.EnsureContrast(baseColor);
    }

    public void Evaluate()
    {
        if (_active) _tracker.Tick(Services.Clock());
        ExpireNews();
        if (Watched) RefreshAudio();
        Publish(); Schedule();
    }

    // Read once a second while expanded only. Matching the app to its audio processes can enumerate windows,
    // so it is cached per app and song.
    private void RefreshAudio()
    {
        var s = State;
        if (s.Form == NowPlayingForm.Hidden || IsDemo) { _volume = null; _device = null; _deviceId = null; return; }
        string key = s.AppId + "\u001f" + s.Track.Title;
        try
        {
            FindAudioApp(key, s);
            var audio = Services.ReadAudio(_audioApp);
            // A silent app still says the output it played on last. After a switch, it's the new one that counts.
            if (audio.Active) _followDefault = false;
            else if (_followDefault) audio = Services.ReadAudio(null);
            string? before = _deviceId;
            _volume = audio.Volume;
            _device = audio.Device;
            _deviceId = audio.DeviceId;
            RefreshOutputs(before);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _volume = null; _device = null; _deviceId = null; }
    }

    // Matching can fail until the song shows up in a window's title, so a miss is tried again.
    private void FindAudioApp(string key, NowPlayingState s)
    {
        if (key == _audioAppKey && _audioApp != null) return;
        _audioAppKey = key; _audioApp = Services.ResolveAudioApp(s.AppId, s.Track.Title);
    }

    private void SetStatus(string status)
    {
        if (Status == status) return;
        Status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Publish(bool force = false)
    {
        WantBoost();
        var s = State;
        // Before notifying: the host applies the incoming view while handling PresentationChanged.
        if (_lastForm == NowPlayingForm.Next && s.Form == NowPlayingForm.Playing && s.TrackKey == _lastNextKey)
        { _slideToken++; _slidePending = true; }
        else if (s.Form != _lastForm) _slidePending = false;
        NoticeSong(s);
        _lastForm = s.Form; _lastNextKey = s.NextTrackKey;
        var art = ArtFor(s.TrackKey);
        // Only what is visible: the arc moves in whole degrees (collapsed), and the times in whole seconds (expanded).
        bool expanded = _drawerOpen || Presentation.Visibility == CardVisibility.Expanded;
        int step = s.Progress is { } p ? expanded ? (int)s.Position.TotalSeconds : (int)Math.Round(p * 360) : -1;
        string signature = $"{IsPrivate}|{Presentation.ContentKey}|{Presentation.Visibility}|{Presentation.CardColor}|{art.Image?.GetHashCode()}|{s.Track}|{s.NextTrack}|{step}|{s.Controls}|{s.SessionCount}|{s.SessionIndex}|{CurrentVolume}|{CurrentDevice}|{CurrentBoost}|{News}|{OutputInUse}|{string.Join(',', Outputs)}|{(expanded ? Scrobble : null)}|{_sweepToken}|{(s.Form == NowPlayingForm.Hidden ? ScrobbleSummary : "")}";
        _musicMini.NotifyChanged();
        if (!force && signature == _lastSignature) return;
        _lastSignature = signature;
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Schedule()
    {
        if (!_active || _source == null) { _timer?.Stop(); return; }
        var now = Services.Clock();
        var next = _tracker.NextTick(now);
        // The volume ring follows the mixer once a second while expanded.
        if (Watched && (next == null || next > now + NowPlayingTracker.ProgressTick)) next = now + NowPlayingTracker.ProgressTick;
        if (next is not { } target) { _timer?.Stop(); return; }
        if (target - now < TimeSpan.FromMilliseconds(50)) target = now + TimeSpan.FromMilliseconds(50);
        _timer?.Stop();
        _timer ??= new DispatcherTimer();
        if (_timer.Tag == null) { _timer.Tick += (_, _) => { _timer.Stop(); Evaluate(); }; _timer.Tag = this; }
        _timer.Interval = target - now; _timer.Start();
    }

    public CardPresentation Presentation
    {
        get
        {
            var s = State;
            if (_demo == null && (!IsEnabled || s.Form == NowPlayingForm.Hidden)) return CardPresentation.Hidden;
            var visibility = _hovered || _demoExpanded ? CardVisibility.Expanded : CardVisibility.Normal;
            // Position, play/pause glyph and volume stay out of the key so they update in place.
            return new(visibility, SurfaceFor(s.TrackKey), $"{s.Form}|{s.SessionId}|{s.TrackKey}|{s.SessionCount > 1}");
        }
    }

    public FrameworkElement CreateContentView()
    {
        var view = new MusicCardView();
        view.PlayPausePressed += TogglePlayPause;
        view.PreviousPressed += Previous;
        view.NextPressed += Next;
        view.ArtPressed += OnCardClicked;
        view.SeekCommitted += Seek;
        view.VolumeChangeRequested += ChangeVolume;
        view.VolumeDragged += SetVolume;
        view.BoostLevelRequested += ChangeBoost;
        view.OutputPicked += SwitchOutput;
        view.AppPicked += SelectSession;
        view.ProfilePressed += () => Services.Scrobbler()?.OpenProfile();
        view.SignInPressed += ScrobblerModule.OpenSettings;
        view.BoostPressed += ToggleBoost;
        view.PreviousSourcePressed += () => CycleSession(-1);
        view.NextSourcePressed += () => CycleSession(1);
        return view;
    }
    public void ApplyContent(FrameworkElement view) => ApplyDrawerCard(view, Presentation.Visibility == CardVisibility.Expanded);

    public void ApplyDrawerCard(FrameworkElement view, bool expanded)
    {
        if (view is not MusicCardView card) return;
        var s = State;
        if (IsPrivate) s = s with { Track = new MediaTrack("Music", "", ""), NextTrack = null, NextTrackKey = null };
        string? next = s.NextTrackKey;
        card.Apply(new(s, AppTitle(s.AppId), ArtFor(s.TrackKey).Image, SurfaceFor(s.TrackKey))
        {
            Volume = CurrentVolume, Boost = CurrentBoost, News = News, Outputs = Outputs, OutputInUse = OutputInUse,
            Apps = expanded ? AppChoices : [], Scrobble = expanded ? Scrobble : null,
            NextArt = next == null ? null : ArtFor(next).Image, NextSurface = next == null ? null : SurfaceFor(next),
            SlideToken = _slidePending ? _slideToken : 0, SweepToken = _sweepPending && !expanded ? _sweepToken : 0, Fresh = SongIsFresh
        }, expanded);
        _slidePending = _sweepPending = false;
    }

    public void SetHovered(bool hovered)
    {
        _hovered = hovered;
        WatchedChanged();
    }

    public void SetDrawerOpen(bool open)
    {
        _drawerOpen = open;
        WatchedChanged();
    }

    private void WatchedChanged()
    {
        _tracker.SetHovered(Watched, Services.Clock());
        if (Watched) RefreshAudio();
        Publish(true); Schedule();
    }

    public void OnCardClicked()
    {
        if (State.Form == NowPlayingForm.Hidden || IsDemo) return;
        try { Services.Activate(State.AppId, State.Track.Title); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    public void TogglePlayPause() => Command(s => _source!.TogglePlayPauseAsync(s), State.Controls.PlayPause);
    public void Next() => Command(s => _source!.NextAsync(s), State.Controls.Next);
    public void Previous() => Command(s => _source!.PreviousAsync(s), State.Controls.Previous);
    // The app expects an absolute position, so the timeline's start is added back.
    public void Seek(double fraction)
    {
        var start = _source?.Sessions.FirstOrDefault(x => x.SessionId == State.SessionId)?.Timeline.Start ?? TimeSpan.Zero;
        Command(s => _source!.SeekAsync(s, start + State.Duration * Math.Clamp(fraction, 0, 1)), State.CanSeek);
    }
    private IReadOnlyList<PillChoice> AppChoices => IsDemo ? _demoApps
        : _tracker.Apps(Services.Clock()).Select(a => new PillChoice(a.SessionId, AppTitle(a.AppId))).ToList();
    public void SelectSession(string sessionId)
    {
        if (IsDemo) { _demo = _demo! with { SessionId = sessionId }; Publish(); return; }
        _tracker.SelectSession(sessionId, Services.Clock());
        if (Watched) RefreshAudio();
        Publish(); Schedule();
    }
    // step: 1 for the next app (by first seen), -1 for the previous one.
    public void CycleSession(int step = 1) { if (IsDemo) return; _tracker.CycleSession(Services.Clock(), step); Publish(); Schedule(); }

    public void Resume(string sessionId)
    {
        if (_source == null || IsDemo) return;
        var session = _source.Sessions.FirstOrDefault(s => s.SessionId == sessionId);
        if (session != null && session.State != MediaPlaybackState.Playing && session.Controls.PlayPause)
        {
            _ = _source.TogglePlayPauseAsync(sessionId);
            Publish();
        }
    }

    public void OpenApp(string? appId = null)
    {
        appId ??= Settings.LastAppId;
        if (string.IsNullOrEmpty(appId) || Settings.IgnoredApps.Contains(appId, StringComparer.OrdinalIgnoreCase)) return;
        var window = MediaAppMatch.BestWindow(appId, "", AppWindows.List());
        if (window != null)
        {
            Services.Activate(appId, "");
            return;
        }
        Services.LaunchApp(appId);
    }

    public string AppTitle(string appId)
    {
        try { return Services.ResolveAppName(appId); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return AppName(appId); }
    }

    private void Command(Func<string, Task<bool>> run, bool allowed)
    {
        if (_source == null || !allowed || State.Form == NowPlayingForm.Hidden || IsDemo) return;
        _ = run(State.SessionId);
    }

    // Readable app name from a session's AppUserModelID; hashed IDs fall back to "Media" (plan §U0 notes).
    public static string AppName(string appId)
    {
        if (string.IsNullOrEmpty(appId)) return "Media";
        string name = appId;
        int bang = name.IndexOf('!');
        if (bang >= 0) name = name[(bang + 1)..];
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        int dot = name.LastIndexOf('.');
        if (dot >= 0 && dot < name.Length - 1) name = name[(dot + 1)..];
        bool hashed = name.Length >= 12 && name.All(Uri.IsHexDigit);
        if (hashed || name.Length == 0) return "Media";
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    public Geometry LauncherIcon => MaterialSymbols.MusicNote;
    public Color LauncherColor => State.Form != NowPlayingForm.Hidden ? SurfaceFor(State.TrackKey)
        : _tracker.LastPaused is { } last ? SurfaceFor(last.TrackKey) : DefaultSurface;

    private static string? ReopenableApp => Settings.LastAppId is { Length: > 0 } app
        && !Settings.IgnoredApps.Contains(app, StringComparer.OrdinalIgnoreCase) ? app : null;

    // Nothing playing: the last song, ready to carry on, or the app it came from.
    public DrawerHome? Home
    {
        get
        {
            if (!IsDemo && _tracker.LastPaused is { } last)
            {
                string title = IsPrivate || last.Track.Title.Length == 0 ? "Resume music" : last.Track.Title;
                string artist = IsPrivate ? "" : last.Track.Artist;
                var can = last.Controls;
                return new DrawerHome(title, null, AppTitle(last.AppId), $"{last.SessionId}|{last.TrackKey}|{title}|{artist}|{can}|{ScrobbleSummary}", () =>
                {
                    var parts = new List<FrameworkElement> { PodHome.Marquee(title, "Allo") };
                    if (artist.Length > 0) parts.Add(PodHome.Note(artist, "Allo"));
                    parts.Add(PodHome.Transport(can.Previous ? () => Skip(last.SessionId, forward: false) : null,
                        can.PlayPause ? () => Resume(last.SessionId) : null, can.Next ? () => Skip(last.SessionId, forward: true) : null));
                    AddScrobbleStatus(parts, SurfaceFor(last.TrackKey));
                    return parts;
                });
            }
            string? app = ReopenableApp;
            return new DrawerHome("Play something", null, "Play something", $"none|{app}|{ScrobbleSummary}", () =>
            {
                var parts = new List<FrameworkElement> { PodHome.Giant("Play it", 34, font: "Allo"),
                    PodHome.Note("Songs from Spotify, your browser and other apps show up here.", "Allo") };
                if (app != null) parts.Add(PodHome.Row(PodHome.Button("Open " + AppTitle(app), () => OpenApp(app), filled: true, DefaultSurface, "Allo")));
                AddScrobbleStatus(parts, DefaultSurface);
                return parts;
            });
        }
    }

    public void HomeClicked()
    {
        if (IsDemo) return;
        if (_tracker.LastPaused is not { } last) { OpenApp(); return; }
        try { Services.Activate(last.AppId, last.Track.Title); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    private void Skip(string sessionId, bool forward)
    {
        if (_source == null || IsDemo) return;
        _ = forward ? _source.NextAsync(sessionId) : _source.PreviousAsync(sessionId);
    }
}
