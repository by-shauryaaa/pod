using System.Diagnostics;
using System.IO;
using AgyPet.Native;
using AgyPet.Utils;

namespace AgyPet.Boost;

public enum BoostState { Off, On, Unavailable }

// What the music card shows. Reason says in one line why boost can't work right now.
public sealed record BoostStatus(BoostState State, string? Reason = null) { public static BoostStatus Off { get; } = new(BoostState.Off); }

// What the Music mod wants: the app that's playing (null when unknown), and the outputs with boost on and how much each.
// AppId tells apps apart; App finds the app's processes.
internal sealed record BoostWish(string AppId, Func<string, string?, bool>? App, bool Playing, IReadOnlyDictionary<string, float> Outputs)
{
    public static BoostWish Nothing { get; } = new("", null, false, new Dictionary<string, float>());
    public bool Same(BoostWish other) => AppId == other.AppId && App == other.App && Playing == other.Playing && Outputs.Count == other.Outputs.Count
        && Outputs.All(o => other.Outputs.TryGetValue(o.Key, out float gain) && gain == o.Value);
}

internal sealed class BoostServices
{
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();
    public Func<TimeSpan> Clock { get; init; } = () => Monotonic.Elapsed;
    // The app's processes that are playing right now, and where.
    public Func<Func<string, string?, bool>, IReadOnlyList<BoostTarget>> Playing { get; init; } = app => AppSounds(app, microphones: false);
    public Func<Func<string, string?, bool>, bool> UsesMicrophone { get; init; } = app => AppSounds(app, microphones: true).Count > 0;
    public Func<BoostTarget, float, IBoostRun> Start { get; init; } = (target, gain) => new BoostRun(Environment.ProcessPath!, target, gain, AppDataStore.LocalDir);
    // An output's volume in Windows, 0 to 100, or null when it can't be read.
    public Func<string, int?> Volume { get; init; } = AppAudioVolume.VolumeOf;
    // Puts back what can be put back. Returns whether something is still waiting for its app or output.
    public Func<bool> PutBack { get; init; } = () => new SavedVolumes(AppDataStore.LocalDir).PutBack().Count > 0;
    public Func<bool> AnySaved { get; init; } = () => new SavedVolumes(AppDataStore.LocalDir).Any;
    public bool UseTimer { get; init; } = true;

    private static List<BoostTarget> AppSounds(Func<string, string?, bool> app, bool microphones)
    {
        var found = new List<BoostTarget>();
        var known = new Dictionary<uint, bool>();
        foreach (var session in BoostAudio.AllSessions(microphones))
        {
            if (session.Playing)
            {
                if (!known.TryGetValue(session.ProcessId, out bool match))
                {
                    var (name, family) = AppWindows.Describe(session.ProcessId);
                    known[session.ProcessId] = match = name.Length > 0 && app(name, family);
                }
                if (match) found.Add(new(session.ProcessId, session.DeviceId));
            }
            session.Release();
        }
        return found;
    }
}

// Decides when the boost helper runs, and puts volumes back when a helper couldn't. Works on its own thread, once a second while music plays
// and boost is on for some output; otherwise it does nothing.
internal sealed class VolumeBoost : IDisposable
{
    // Windows 11. The way boost captures one app isn't documented for Windows 10.
    public static bool Supported { get; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    public static readonly TimeSpan PausedStop = TimeSpan.FromSeconds(10), AskedPause = TimeSpan.FromMinutes(1), TryAgain = TimeSpan.FromSeconds(1.5);
    public const int MostFailures = 5;

    private readonly BoostServices _services;
    private readonly object _turn = new();
    private readonly Timer? _timer;
    private volatile BoostWish _wish = BoostWish.Nothing;
    private volatile IBoostRun? _run;
    private BoostTarget _target;
    private float _gain;
    private TimeSpan? _silentSince;
    private TimeSpan _notBefore, _startedAt;
    private int _failures;
    private (string App, string Outputs) _failedFor;
    private string? _gaveUp;
    private bool _waiting, _disposed;
    private volatile BoostStatus _status = BoostStatus.Off;

    public BoostStatus Status => _status;
    public event Action? Changed; // On any thread.
    // Someone turned this output below 100 %, with the volume keys for example. Boost only goes on top of a full volume.
    public event Action<string>? TurnedDown; // On any thread.
    // Whether it still has hold of an app's sound.
    public bool Running => _run != null;

    public VolumeBoost(BoostServices? services = null)
    {
        _services = services ?? new BoostServices();
        if (_services.UseTimer) _timer = new Timer(_ => Tick());
    }

    // After a crash or an update, volumes may still be turned down from last time.
    public void Start() { _waiting = _services.AnySaved(); Schedule(soon: true); }

    public void Want(BoostWish wish)
    {
        if (wish.Same(_wish)) return;
        _wish = wish;
        Schedule(soon: true);
    }

    private bool Needed => _run != null || _waiting || _wish is { Playing: true, Outputs.Count: > 0 };

    private void Schedule(bool soon = false)
    {
        if (_disposed) return;
        try { if (Needed) _timer?.Change(soon ? 0 : _run == null && _waiting ? 5000 : 1000, Timeout.Infinite); }
        catch (ObjectDisposedException) { }
    }

    internal void Tick()
    {
        if (!Monitor.TryEnter(_turn)) return; // The one that's running schedules the next.
        BoostStatus before = _status;
        try { if (!_disposed) _status = Decide(_wish, _services.Clock()); }
        catch (Exception ex) when (ex is BoostAudioException or IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or TimeoutException) { CrashLog.Write("VolumeBoost", ex); }
        finally { Monitor.Exit(_turn); }
        if (_status != before) Changed?.Invoke();
        Schedule();
    }

    private BoostStatus Decide(BoostWish wish, TimeSpan now)
    {
        // Turning boost off and on, or another app, gives it a fresh chance.
        var tryingFor = (wish.AppId, string.Join('|', wish.Outputs.Keys.Order(StringComparer.Ordinal)));
        if (tryingFor != _failedFor) { _failedFor = tryingFor; _failures = 0; _gaveUp = null; _notBefore = TimeSpan.Zero; }

        if (_run is { Ended: true } over)
        {
            _run = null; PutBack();
            if (now - _startedAt > TimeSpan.FromSeconds(30)) _failures = 0; // It worked for a while, so this is a new problem.
            switch (over.End)
            {
                case BoostEnd.Asked: _notBefore = now + AskedPause; break; // pod is being updated or erased.
                case BoostEnd.AppClosed: break;
                case BoostEnd.Silent: _gaveUp = "Can't boost this"; break;
                default:
                    _notBefore = now + TryAgain;
                    if (++_failures >= MostFailures) _gaveUp = "Boost stopped";
                    break;
            }
        }
        else if (_run == null && _waiting) PutBack();

        if (!Supported && _services.UseTimer || wish.Outputs.Count == 0 || wish.AppId.Length == 0) { Stop(); return BoostStatus.Off; }
        if (!wish.Playing)
        {
            _silentSince ??= now;
            if (now - _silentSince >= PausedStop) Stop();
            return _run != null ? _status : BoostStatus.Off;
        }
        _silentSince = null;

        if (wish.App == null) { Stop(); return new(BoostState.Unavailable, "No sound found"); }
        var playing = _services.Playing(wish.App);
        if (playing.Count == 0) return _run != null ? _status : BoostStatus.Off; // Between songs, for example.
        var target = _run != null && playing.Contains(_target) ? _target : playing[0];
        if (_run != null && target != _target) Stop();
        // Every output has its own setting, so plugging in headphones doesn't boost them too.
        if (!wish.Outputs.TryGetValue(target.DeviceId, out float gain)) { Stop(); return BoostStatus.Off; }
        if (_services.Volume(target.DeviceId) < 100) { Stop(); TurnedDown?.Invoke(target.DeviceId); return BoostStatus.Off; }
        // A call would be boosted and delayed as well, and could echo.
        if (_services.UsesMicrophone(wish.App)) { Stop(); return new(BoostState.Unavailable, "Mic in use"); }
        if (_gaveUp != null) return new(BoostState.Unavailable, _gaveUp);
        if (_run == null)
        {
            if (now < _notBefore) return _status;
            _run = _services.Start(target, gain); _target = target; _gain = gain; _startedAt = now;
        }
        else if (_gain != gain) _run.Gain = _gain = gain;
        return new(BoostState.On);
    }

    private void Stop()
    {
        if (_run == null) return;
        _run.Stop(); _run = null;
        PutBack();
    }

    // Still waiting if it fails, so it's tried again.
    private void PutBack() { _waiting = true; _waiting = _services.PutBack(); }

    // The helper puts the volume back by itself as soon as pod lets go of it, even if pod is closing.
    public void Dispose()
    {
        lock (_turn)
        {
            if (_disposed) return;
            _disposed = true; _timer?.Dispose();
            _run?.Stop(); _run = null;
        }
    }
}
