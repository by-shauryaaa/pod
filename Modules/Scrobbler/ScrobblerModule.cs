using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Windows.Threading;
using AgyPet.Config;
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

// Scrobbles what Windows' media controls report to Last.fm (plan §3), also when the Music card is hidden or switched off. It has no card of
// its own: the Music card shows how the song is doing (NowFor) and lights up when one has been sent (Scrobbled).
public sealed class ScrobblerModule : IModule, IModuleLifecycle
{
    public const string ModuleId = "scrobbler";
    public static readonly TimeSpan SettledAfter = TimeSpan.FromSeconds(4);

    public ScrobblerServices Services { get; private set; }
    private readonly ScrobbleTracker _tracker = new();
    private LastFmClient _client;
    private IMediaSource? _source;
    private DispatcherTimer? _timer;
    private Dispatcher? _dispatcher;
    private bool _started, _active, _sending, _opening;
    private int _generation;
    private LastFmApp? _app;
    private LastFmSession? _session;
    private ScrobblerState _problem = ScrobblerState.Listening; // ReconnectNeeded / CheckKey until the account changes
    private readonly Queue<(ScrobbleRequest Request, int Attempt)> _outbox = new();
    private readonly List<(ScrobbleRequest Request, int Attempt, TimeSpan At)> _retries = new();
    private readonly List<string> _seenApps = new();
    // What became of each play, by its number.
    private readonly Dictionary<long, (ScrobbleStage? Stage, TimeSpan At)> _outcomes = new();
    private string? _lastProblem;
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
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? StatusChanged;
    // A play's stage changed.
    public event EventHandler? Progressed;
    // Last.fm has accepted this app's song.
    public event Action<string, ScrobbleSong>? Scrobbled;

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
        Progressed?.Invoke(this, EventArgs.Empty);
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
        _active = false;
        DropSource();
        _timer?.Stop();
        _tracker.Clear();
        _outbox.Clear(); _retries.Clear(); _outcomes.Clear();
        UpdateStatus();
    }

    private void SourceChanged(object? sender, EventArgs e)
    {
        if (_source == null) return;
        foreach (var session in _source.Sessions)
            if (!_seenApps.Contains(session.AppId, StringComparer.OrdinalIgnoreCase)) { _seenApps.Add(session.AppId); StatusChanged?.Invoke(this, EventArgs.Empty); }
        _tracker.Update(_source.Sessions, Services.Clock(), Services.WallClock());
        Pump();
    }

    // Ticks the tracker, moves due retries to the outbox, sends, reschedules.
    public void Evaluate()
    {
        var now = Services.Clock();
        if (_active) _tracker.Tick(now);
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
        Schedule();
    }

    private void Handle(ScrobbleRequest request, int attempt, ScrobbleOutcome outcome)
    {
        switch (outcome.Result)
        {
            case ScrobbleResult.Accepted:
                LastScrobble = (request.Title, request.Artist, Services.WallClock());
                _lastProblem = null;
                Reached(request, ScrobbleStage.Sent);
                Scrobbled?.Invoke(request.AppId, new ScrobbleSong(request.Artist, request.Title, request.Album));
                break;
            case ScrobbleResult.Ignored:
                _lastProblem = $"Last.fm ignored {request.Title}: {outcome.IgnoredReason}";
                Reached(request, ScrobbleStage.Skipped);
                break;
            case ScrobbleResult.Transient when attempt < Services.RetryDelays.Count:
                _retries.Add((request, attempt + 1, Services.Clock() + Services.RetryDelays[attempt]));
                Reached(request, ScrobbleStage.Offline);
                break;
            case ScrobbleResult.Transient:
                LostPlays++;
                Reached(request, null);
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
                Reached(request, ScrobbleStage.Skipped);
                break;
        }
    }

    // Null: it was lost, and there's nothing useful to say about that on the artwork. Settings has the count.
    private void Reached(ScrobbleRequest request, ScrobbleStage? stage)
    {
        if (_outcomes.Count >= 64) foreach (long old in _outcomes.Keys.Order().Take(32).ToList()) _outcomes.Remove(old);
        _outcomes[request.PlayId] = (stage, Services.Clock());
        Progressed?.Invoke(this, EventArgs.Empty);
    }

    // How this app's song is doing. Null when there's nothing to say: not connected, switched off, or a song that can't count.
    public ScrobbleNow? NowFor(string appId, MediaTrack track)
    {
        if (!IsEnabled || !IsConnected) return null;
        if (_problem != ScrobblerState.Listening) return new(ScrobbleStage.SignIn);
        if (!_active || ScrobbleMetadata.Clean(appId, track) is not { } song) return null;
        var now = Services.Clock();
        var play = _tracker.Plays(now).FirstOrDefault(p => string.Equals(p.AppId, appId, StringComparison.OrdinalIgnoreCase) && ScrobbleIdentity.Of(p.Artist, p.Title) == song.Identity);
        if (play == null) return null;
        if (_outcomes.TryGetValue(play.PlayId, out var outcome))
            return outcome.Stage is { } stage ? new(stage, 1, Settled: stage == ScrobbleStage.Sent && now - outcome.At >= SettledAfter) : null;
        if (play.Due is not { } due) return null; // Under 30 seconds.
        return new(ScrobbleStage.Counting, Math.Clamp(play.Listened / due, 0, 1), play.Scrobbled || play.Listened > due ? TimeSpan.Zero : due - play.Listened);
    }

    private void Schedule()
    {
        var now = Services.Clock();
        TimeSpan? next = _active ? _tracker.NextDue(now) : null;
        void Consider(TimeSpan at) { if (next == null || at < next) next = at; }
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

    // One line for Music's drawer card, and what pressing it does.
    public string Summary => State is ScrobblerState.ReconnectNeeded or ScrobblerState.CheckKey ? "Sign in to Last.fm again"
        : !IsConnected ? "Connect Last.fm"
        : !IsEnabled ? "Last.fm is switched off"
        : LastScrobble is { } last && !AgyPet.Utils.PodPrivacy.Hides(AgyPet.Utils.PodPrivacy.Music) ? "Last sent: " + last.Title
        : "Last.fm is on";

    public void SummaryPressed()
    {
        if (IsConnected && IsEnabled && _problem == ScrobblerState.Listening) OpenProfile();
        else OpenSettings();
    }

    public static void OpenSettings() => MainWindow.Instance?.OpenSettingsWindow(ModuleId);

    public void OpenProfile()
    {
        if (Username is not { Length: > 0 } user) return;
        try { Services.OpenBrowser(new Uri("https://www.last.fm/user/" + Uri.EscapeDataString(user))); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}
