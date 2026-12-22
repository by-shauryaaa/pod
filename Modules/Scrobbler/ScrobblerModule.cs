using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Music;
using AgyPet.Modules.Scrobbler.LastFm;
using AgyPet.Security;
using Microsoft.Win32;

namespace AgyPet.Modules.Scrobbler;

public sealed class ScrobblerServices
{
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();
    public Func<TimeSpan> Clock { get; init; } = () => Monotonic.Elapsed;
    public Func<DateTimeOffset> WallClock { get; init; } = () => DateTimeOffset.Now;
    // Its own GSMTC source, so scrobbling works with the Music card off (plan §5.1).
    public Func<Dispatcher, Task<IMediaSource?>> CreateSource { get; init; } = async d => await GsmtcMediaSource.CreateAsync(d);
    public HttpClient Http { get; init; } = LastFmClient.SharedHttp;
    public ISecretStore Secrets { get; init; } = CredentialManagerStore.Instance;
    public Action<Uri> OpenBrowser { get; init; } = uri => Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
    // The wait between sign-in polls.
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;
    // A failed send is retried after each delay in turn, in memory only, then counted as lost [S-06].
    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } = new[] { TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5) };
    public bool UseSystemEvents { get; init; } = true;
}

public enum ScrobblerState { Disabled, NotConnected, Starting, Unavailable, Listening, ReconnectNeeded, CheckKey }

// Scrobbles what Windows' media controls report to Last.fm (plan §3). Its card is hidden except for a 2 s flash
// after each accepted scrobble; the drawer has its last scrobble and the way to your profile.
public sealed class ScrobblerModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle
{
    public const string ModuleId = "scrobbler";
    public static readonly Color Surface = PodPalette.Paper;
    public static readonly TimeSpan FlashTime = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan LeaveHold = TimeSpan.FromSeconds(1);

    public ScrobblerServices Services { get; private set; }
    private readonly ScrobbleTracker _tracker = new();
    private LastFmClient _client;
    private IMediaSource? _source;
    private DispatcherTimer? _timer;
    private Dispatcher? _dispatcher;
    private bool _started, _active, _hovered, _sending, _opening;
    private int _generation;
    private LastFmApp? _app;
    private LastFmSession? _session;
    private ScrobblerState _problem = ScrobblerState.Listening; // ReconnectNeeded / CheckKey until the account changes
    private readonly Queue<(ScrobbleRequest Request, int Attempt)> _outbox = new();
    private readonly List<(ScrobbleRequest Request, int Attempt, TimeSpan At)> _retries = new();
    private readonly List<string> _seenApps = new();
    private (long PlayId, string Title, string Artist)? _flash;
    private TimeSpan _flashUntil;
    private string? _lastSignature, _lastProblem;
    private static ScrobblerSettings Settings => SettingsService.Instance.Scrobbler;

    public ScrobblerModule(ScrobblerServices? services = null)
    {
        Services = services ?? new ScrobblerServices();
        _client = new LastFmClient(Services.Http);
    }
    public void UseServices(ScrobblerServices services)
    {
        if (_started) throw new InvalidOperationException("Set services before Start.");
        Services = services;
        _client = new LastFmClient(services.Http);
    }

    public string Id => ModuleId;
    public string Name => "Scrobbler";
    public string Description => "Scrobbles what Windows media controls play to Last.fm";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Medium;
    public bool IsEnabled { get => SettingsService.Instance.ScrobblerEnabled; set => SettingsService.Instance.ScrobblerEnabled = value; }
    public bool IsConnected => _app != null && _session != null;
    public string? Username => _session?.Username;
    // The stored key and secret, so Settings can reconnect without asking for the secret again.
    public LastFmApp? SavedApp => _app;
    public ScrobblerState State { get; private set; } = ScrobblerState.Disabled;
    public string Status { get; private set; } = "Disabled";
    public (string Title, string Artist, DateTimeOffset At)? LastScrobble { get; private set; }
    public int LostPlays { get; private set; }
    // AUMIDs seen this session, for the Settings ignore list.
    public IReadOnlyList<string> SeenApps => _seenApps;
    public bool IsTimerRunning => _timer?.IsEnabled == true;
    public string? FlashTitle => _flash?.Title;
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
        LoadCredentials();
        Reconcile();
    }

    public void Stop()
    {
        if (!_started) return;
        Deactivate();
        _started = false;
        SettingsService.Instance.PropertyChanged -= SettingsChanged;
        if (Services.UseSystemEvents) SystemEvents.PowerModeChanged -= PowerChanged;
    }

    private void SettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(SettingsService.ScrobblerEnabled) or nameof(SettingsService.Scrobbler))) return;
        _tracker.SetIgnored(Settings.IgnoredApps);
        Reconcile();
        PropertyChanged?.Invoke(this, new(nameof(IsEnabled)));
        if (_active) SourceChanged(this, EventArgs.Empty);
    }

    // Before sleep the counting plays pause; on resume the source is rebuilt (sessions go stale) and the new
    // sessions adopt the plays (plan §3.3).
    private void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) _dispatcher?.BeginInvoke(() => _tracker.Suspend(Services.Clock()));
        else if (e.Mode == PowerModes.Resume) _dispatcher?.BeginInvoke(() => { if (_started && _active) { DropSource(); OpenSource(); } });
    }

    // Active only while enabled, connected and without an account problem.
    private void Reconcile()
    {
        bool want = _started && IsEnabled && IsConnected && _problem == ScrobblerState.Listening;
        if (want && !_active) Activate();
        else if (!want && _active) Deactivate();
        UpdateStatus();
        Publish(true);
    }

    private void Activate()
    {
        _active = true;
        _tracker.SetIgnored(Settings.IgnoredApps);
        OpenSource();
    }

    private async void OpenSource()
    {
        int generation = ++_generation;
        _opening = true;
        UpdateStatus();
        IMediaSource? source;
        try { source = await Services.CreateSource(_dispatcher ?? Dispatcher.CurrentDispatcher); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { source = null; }
        if (generation != _generation || !_active) { source?.Dispose(); return; }
        _opening = false;
        _source = source;
        if (_source == null) { UpdateStatus(); return; }
        _source.Changed += SourceChanged;
        SourceChanged(this, EventArgs.Empty);
    }

    private void DropSource()
    {
        _generation++;
        _opening = false;
        if (_source != null) { _source.Changed -= SourceChanged; _source.Dispose(); _source = null; }
    }

    private void Deactivate()
    {
        _active = _hovered = false;
        DropSource();
        _timer?.Stop();
        _tracker.Clear();
        _outbox.Clear(); _retries.Clear();
        _flash = null;
        UpdateStatus();
        Publish(true);
    }

    private void SourceChanged(object? sender, EventArgs e)
    {
        if (_source == null) return;
        foreach (var session in _source.Sessions)
            if (!_seenApps.Contains(session.AppId, StringComparer.OrdinalIgnoreCase)) { _seenApps.Add(session.AppId); StatusChanged?.Invoke(this, EventArgs.Empty); }
        _tracker.Update(_source.Sessions, Services.Clock(), Services.WallClock());
        Pump();
    }

    // Ticks the tracker, expires the flash, moves due retries to the outbox, sends, reschedules.
    public void Evaluate()
    {
        var now = Services.Clock();
        if (_active) _tracker.Tick(now);
        if (_flash != null && !_hovered && now >= _flashUntil) _flash = null;
        foreach (var retry in _retries.Where(r => r.At <= now).ToList())
        {
            _retries.Remove(retry);
            _outbox.Enqueue((retry.Request, retry.Attempt));
        }
        Pump();
    }

    private void Pump()
    {
        foreach (var request in _tracker.TakeDue()) _outbox.Enqueue((request, 0));
        Drain();
        UpdateStatus();
        Publish();
        Schedule();
    }

    // One request at a time; the outcome decides what happens next (plan §3.4).
    private async void Drain()
    {
        if (_sending) return;
        _sending = true;
        try
        {
            while (_active && _app != null && _session != null && _outbox.TryDequeue(out var item))
            {
                ScrobbleOutcome outcome;
                try { outcome = await _client.ScrobbleAsync(_app, _session, item.Request, CancellationToken.None); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { outcome = new(ScrobbleResult.Transient); }
                if (!_active) break;
                Handle(item.Request, item.Attempt, outcome);
            }
        }
        finally { _sending = false; }
        UpdateStatus();
        Publish();
        Schedule();
    }

    private void Handle(ScrobbleRequest request, int attempt, ScrobbleOutcome outcome)
    {
        switch (outcome.Result)
        {
            case ScrobbleResult.Accepted:
                LastScrobble = (request.Title, request.Artist, Services.WallClock());
                _lastProblem = null;
                if (request.PlayId >= 0) Flash(request.PlayId, request.Title, request.Artist);
                break;
            case ScrobbleResult.Ignored:
                _lastProblem = $"Last.fm ignored {request.Title}: {outcome.IgnoredReason}";
                break;
            case ScrobbleResult.Transient when attempt < Services.RetryDelays.Count:
                _retries.Add((request, attempt + 1, Services.Clock() + Services.RetryDelays[attempt]));
                break;
            case ScrobbleResult.Transient:
                LostPlays++;
                _lastProblem = $"Couldn't reach Last.fm · {LostPlays} {(LostPlays == 1 ? "play" : "plays")} lost this session";
                break;
            case ScrobbleResult.ReconnectNeeded:
                _problem = ScrobblerState.ReconnectNeeded;
                Reconcile();
                break;
            case ScrobbleResult.BadKey:
                _problem = ScrobblerState.CheckKey;
                Reconcile();
                break;
            default:
                _lastProblem = $"Last.fm rejected {request.Title}";
                break;
        }
    }

    private void Flash(long playId, string title, string artist)
    {
        if (!SettingsService.Instance.Scrobbler.ShowFlash) return; // Settings → Music → Show "Scrobbled" in the pod
        _flash = (playId, title, artist);
        _flashUntil = Services.Clock() + FlashTime;
        Publish();
        Schedule();
    }

    private void Schedule()
    {
        var now = Services.Clock();
        TimeSpan? next = _active ? _tracker.NextDue(now) : null;
        void Consider(TimeSpan at) { if (next == null || at < next) next = at; }
        if (_flash != null && !_hovered) Consider(_flashUntil);
        foreach (var retry in _retries) Consider(retry.At);
        if (next is not { } target || _dispatcher == null) { _timer?.Stop(); return; }
        if (target - now < TimeSpan.FromMilliseconds(50)) target = now + TimeSpan.FromMilliseconds(50);
        _timer?.Stop();
        _timer ??= new DispatcherTimer(DispatcherPriority.Normal, _dispatcher);
        if (_timer.Tag == null) { _timer.Tick += (_, _) => { _timer.Stop(); Evaluate(); }; _timer.Tag = this; }
        _timer.Interval = target - now;
        _timer.Start();
    }

    private void UpdateStatus()
    {
        var state = !IsEnabled ? ScrobblerState.Disabled
            : !IsConnected ? ScrobblerState.NotConnected
            : _problem != ScrobblerState.Listening ? _problem
            : !_active ? ScrobblerState.Disabled
            : _source == null ? _opening ? ScrobblerState.Starting : ScrobblerState.Unavailable
            : ScrobblerState.Listening;
        string status = state switch
        {
            ScrobblerState.Disabled => "Disabled",
            ScrobblerState.NotConnected => "Not connected",
            ScrobblerState.Starting => "Starting",
            ScrobblerState.Unavailable => "Media sessions are unavailable",
            ScrobblerState.ReconnectNeeded => "Reconnect needed",
            ScrobblerState.CheckKey => "Check your API key",
            _ => ListeningStatus()
        };
        if (state == State && status == Status) return;
        State = state;
        Status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private string ListeningStatus()
    {
        // The latest outcome wins: a problem until the next accepted scrobble.
        if (_lastProblem != null) return _lastProblem;
        if (LastScrobble is { } last) return $"Last scrobble: {last.Title} · {Ago(Services.WallClock() - last.At)}";
        return "Waiting for music";
    }

    private static string Ago(TimeSpan elapsed) => elapsed.TotalMinutes < 1 ? "just now"
        : elapsed.TotalHours < 1 ? $"{(int)elapsed.TotalMinutes} min ago"
        : $"{(int)elapsed.TotalHours} h ago";

    // --- Account (used by the Settings page) ---

    private void LoadCredentials()
    {
        try
        {
            _app = LastFmCredentials.LoadApp(Services.Secrets);
            _session = _app == null ? null : LastFmCredentials.LoadSession(Services.Secrets);
        }
        catch (SecretStoreException) { _app = null; _session = null; }
    }

    // Runs the browser approval with the pasted key and secret. They are stored only when Last.fm accepts them.
    public async Task<LastFmAuthResult> ConnectAsync(LastFmApp app, CancellationToken cancel)
    {
        var result = await new LastFmAuth(_client, Services.Delay).SignInAsync(app, Services.OpenBrowser, cancel);
        if (!result.Success) return result;
        try
        {
            LastFmCredentials.SaveApp(Services.Secrets, app);
            LastFmCredentials.SaveSession(Services.Secrets, result.Session!);
        }
        catch (SecretStoreException) { return new(LastFmAuthError.Unexpected, null); }
        LoadCredentials();
        _problem = ScrobblerState.Listening;
        Reconcile();
        return result;
    }

    // Deletes the session (and the key and secret too when asked). Last.fm has no revoke call for desktop sessions.
    public void Disconnect(bool forgetKey)
    {
        try
        {
            if (forgetKey) LastFmCredentials.DeleteAll(Services.Secrets);
            else LastFmCredentials.DeleteSession(Services.Secrets);
        }
        catch (SecretStoreException) { }
        LoadCredentials();
        _problem = ScrobblerState.Listening;
        LastScrobble = null; LostPlays = 0; _lastProblem = null;
        Reconcile();
    }

    // --- Card ---

    public CardPresentation Presentation =>
        !IsEnabled || _flash is not { } flash ? CardPresentation.Hidden
            : new CardPresentation(CardVisibility.Normal, Surface, $"flash|{flash.PlayId}");

    private void Publish(bool force = false)
    {
        string signature = $"{Presentation.Visibility}|{Presentation.ContentKey}|{_flash?.Title}";
        if (!force && signature == _lastSignature) return;
        _lastSignature = signature;
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    public FrameworkElement CreateContentView() => new ScrobbleFlashView();

    public void ApplyContent(FrameworkElement view)
    {
        if (view is ScrobbleFlashView flash && _flash is { } current) flash.Apply(current.Title, current.Artist);
    }

    // Hover holds the flash; on leaving it stays at least another second. The card never expands.
    public void SetHovered(bool hovered)
    {
        _hovered = hovered;
        if (!hovered && _flash != null)
        {
            var hold = Services.Clock() + LeaveHold;
            if (hold > _flashUntil) _flashUntil = hold;
        }
        Schedule();
    }

    public void OnCardClicked()
    {
        if (_flash == null) return;
        _flash = null;
        Publish();
        Schedule();
    }

    // --- All modules drawer ---

    public Geometry LauncherIcon => MaterialSymbols.Artist;
    public Color LauncherColor => Surface;
    // The flash is too short to be worth opening; the drawer always shows the home state.
    public CardPresentation? DrawerCard => null;

    public DrawerHome? Home
    {
        get
        {
            static void OpenSettings() => MainWindow.Instance?.OpenSettingsWindow(ModuleId);
            bool reconnect = State is ScrobblerState.ReconnectNeeded or ScrobblerState.CheckKey;
            if (!IsConnected || reconnect)
                return new DrawerHome(reconnect ? Status : "Connect Last.fm", null, reconnect ? Status : "Connect Last.fm", $"off|{Status}", () => new FrameworkElement[]
                {
                    PodHome.Note("Every song you finish gets saved to your profile."),
                    PodHome.Row(PodHome.Button(reconnect ? "Fix it" : "Connect", OpenSettings, filled: true, Surface))
                });
            string note = AgyPet.Utils.PodPrivacy.Hides(AgyPet.Utils.PodPrivacy.Music) ? "Songs you finish are sent to your profile."
                : LastScrobble is { } last ? $"Last sent\n{last.Title}\n{last.Artist}, {Ago(Services.WallClock() - last.At)}"
                : "Songs you finish show up here.";
            return new DrawerHome("Last.fm is on", null, "Last.fm is on", note, () => new FrameworkElement[]
                { PodHome.Note(note), PodHome.Row(PodHome.Button("Your profile", OpenProfile, filled: true, Surface)) });
        }
    }

    public void HomeClicked()
    {
        if (IsConnected) OpenProfile();
        else MainWindow.Instance?.OpenSettingsWindow(ModuleId);
    }

    private void OpenProfile()
    {
        if (Username is not { Length: > 0 } user) return;
        try { Services.OpenBrowser(new Uri("https://www.last.fm/user/" + Uri.EscapeDataString(user))); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    // Settings → Demo: shows the flash without scrobbling anything.
    public void ShowDemo(string title, string artist)
    {
        _dispatcher ??= Dispatcher.CurrentDispatcher;
        Flash(-1, title, artist);
    }

    public void StopDemo()
    {
        if (_flash is not { PlayId: -1 }) return;
        _flash = null;
        Publish();
        Schedule();
    }
}
