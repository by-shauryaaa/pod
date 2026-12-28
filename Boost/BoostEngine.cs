using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AgyPet.Boost;

// Why a boost ended.
internal enum BoostEnd { Asked, AppClosed, OutputLost, Silent, Failed }

internal sealed class BoostStats
{
    public long Frames; public int RanDry, Gaps, VolumeChanges, Blocked, Skips, SpeedChanges;
    public double Correction; // How much faster playback runs right now, to keep the delay the same. 0.001 is 0.1 %.
    public double WaitingMs, LowestWaitingMs = double.MaxValue, HighestWaitingMs, LimitedShare, StartGapMs;
}

// Makes one app louder than Windows allows: turns the app down to 1 %, captures it, makes it louder and plays it on the same output.
//
// Two threads. The sound thread moves the sound and never waits for the disk or for lists of apps. The keeper thread does everything with
// the app's volume: saving it, turning it down, following the user's changes and putting it back.
internal sealed unsafe class BoostEngine : IDisposable
{
    // An entry in the volume mixer that is turned down. Level is what the user set.
    private sealed class Held(AppSession session, float level) { public readonly AppSession Session = session; public volatile float Level = level; }

    private const double Lead = 20, TooLateMs = 100, MostCorrection = 0.001, SettleSeconds = 0.25;
    private const float LoudestTurnedDown = SavedVolumes.TurnedDown * 1.05f;

    private readonly string _deviceId;
    private readonly uint _rate;
    private readonly float _ceiling;
    private readonly ProcessFamily _family;
    private readonly uint _processId;
    private readonly SavedVolumes _saved;
    private readonly Thread _sound, _keeper;
    private readonly ManualResetEventSlim _started = new(), _finished = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly bool _keepOriginal;

    private volatile Held[] _held = [];
    private volatile float _gain;
    private volatile bool _closing, _look, _down;
    private int _changes; // Goes up just before the keeper changes a volume.
    private volatile float _peak; // Loudest captured sample since the keeper last asked.
    private volatile Exception? _problem;
    private BoostEnd? _end;

    // Sound thread only.
    private readonly Limiter _limiter;
    private readonly Stretcher _stretcher = new();
    private float[] _ready = [];
    private double _queueMs = Lead, _speed;
    private long _nextCorrection, _holdFrom, _holdUntil;
    private int _changesSeen, _quietPackets;
    private float _before, _recent;
    private bool _firstTime = true, _skipping;

    // For tests: pretend the output runs at a slightly different speed, turn the correction off, get stuck, or keep changing speed.
    internal double PretendDrift { get; init; }
    internal volatile bool Correct = true;
    internal volatile int GetStuckMs;
    internal bool ForceSpeedSteps { get; init; }

    public BoostStats Stats { get; } = new();
    public string? Problem => _problem?.Message;
    public BoostEnd? End => _finished.IsSet ? _end : null;
    public WaitHandle Finished => _finished.WaitHandle;

    // gain is the boost: 2 is +6 dB. ceiling is the loudest a sample may ever be. keepOriginal is for tests.
    public BoostEngine(uint processId, string deviceId, float gain, SavedVolumes saved, float ceiling = 0.89f, bool keepOriginal = false)
    {
        _processId = processId; _deviceId = deviceId; _gain = gain; _saved = saved; _ceiling = ceiling; _keepOriginal = keepOriginal;
        _family = new(processId);
        _rate = BoostAudio.RateOf(deviceId);
        _limiter = new(_rate, _ceiling);
        _sound = new Thread(Play) { IsBackground = true, Name = "Boost sound", Priority = ThreadPriority.Highest };
        _keeper = new Thread(Keep) { IsBackground = true, Name = "Boost keeper" };
        _sound.Start();
        if (!_started.Wait(8000)) _problem ??= new TimeoutException("Boost didn't start");
        if (_problem != null) { _closing = true; throw new InvalidOperationException("Boost didn't start: " + _problem.Message, _problem); }
        _keeper.Start();
    }

    public float Gain { set => _gain = value; }

    // Fades out, puts the app's volume back and waits for both.
    public void Dispose()
    {
        if (!_closing) { _end ??= BoostEnd.Asked; _closing = true; }
        _wake.Set();
        _finished.Wait(4000);
    }

    // ---- The keeper thread ----

    private sealed class Listener(BoostEngine engine) : IAudioSessionNotification, IAgileObject
    {
        // A new sound starts at its own full volume, and turning it down takes a moment. If it's this app's, the copy goes silent right away.
        public int OnSessionCreated(nint session)
        {
            object control = Marshal.GetObjectForIUnknown(session);
            bool ours = control is IAudioSessionControl2 entry && entry.GetProcessId(out uint process) >= 0 && engine._family.Contains(process);
            if (!ours) return 0;
            Interlocked.Increment(ref engine._changes); engine._look = true; engine._wake.Set();
            return 0;
        }
    }

    private void Keep()
    {
        IAudioSessionManager2? manager = null;
        var listener = new Listener(this);
        try
        {
            manager = BoostAudio.ManagerOf(_deviceId);
            BoostAudio.Check(manager.RegisterSessionNotification(listener), "watch for new sounds");
            var clock = Stopwatch.StartNew();
            double nextLook = 0, nextCheck = 0; int unheard = 0; bool heard = false;
            while (!_closing)
            {
                // Windows says when an app starts a new sound. The regular look is only a safety net.
                double now = clock.Elapsed.TotalSeconds;
                if (now >= nextLook || _look && now >= nextLook - 4.9) { _look = false; Look(manager, turnDown: heard); nextLook = now + 5; }
                Follow();
                if (now >= nextCheck)
                {
                    nextCheck = now + 0.5;
                    // Some protected sound is captured as silence. Then the app must not be turned down.
                    float peak = _peak; _peak = 0;
                    var entries = _held;
                    bool playing = entries.Any(h => h.Level > 0 && !h.Session.Muted && h.Session.Peak > 1e-5f);
                    if (peak > 0 && !heard && !_keepOriginal && Stats.Frames > _rate * 0.6) { heard = true; Look(manager, turnDown: true); }
                    unheard = playing && peak == 0 ? unheard + 1 : 0;
                    if (unheard >= 3) { _end = BoostEnd.Silent; break; }
                    if (!ProcessFamily.Running(_processId)) { _end = BoostEnd.AppClosed; break; }
                }
                _wake.WaitOne(heard ? 500 : 50);
            }
        }
        catch (Exception ex) { _problem ??= ex; }
        finally
        {
            _closing = true;
            _sound.Join(1500);
            try { PutBack(); } catch (Exception ex) { _problem ??= ex; }
            if (_problem != null) _end = _problem is BoostAudioException { OutputLost: true } ? BoostEnd.OutputLost : BoostEnd.Failed;
            if (manager != null) { manager.UnregisterSessionNotification(listener); BoostAudio.Release(manager); }
            _end ??= BoostEnd.Asked;
            _finished.Set();
        }
    }

    // Finds the app's entries in the mixer. New ones are saved first, then turned down.
    private void Look(IAudioSessionManager2 manager, bool turnDown)
    {
        var old = _held.ToDictionary(h => h.Session.Instance);
        var now = new List<Held>(); var added = new List<Held>();
        foreach (var session in BoostAudio.Sessions(manager, _deviceId, _family.Contains))
        {
            if (session.Expired) { session.Release(); continue; }
            if (old.TryGetValue(session.Instance, out var known)) { session.Release(); now.Add(known); continue; }
            if (!session.TryGet(out float level)) { session.Release(); continue; }
            // Still turned down from last time: what the user had is in the file.
            var entry = new Held(session, _saved.LeftOver(session.Id, level) ?? level);
            now.Add(entry); added.Add(entry);
        }
        if (!turnDown) { _held = now.ToArray(); return; }
        // Everything the first time, only the new ones after that.
        var changing = _down ? added : now;
        if (changing.Count > 0) { _saved.Add(changing.Select(h => (h.Session.Id, h.Level))); Interlocked.Increment(ref _changes); }
        _down = true;
        _held = now.ToArray();
        foreach (var entry in changing) entry.Session.TrySet(SavedVolumes.DownLevel(entry.Level));
    }

    // The user, or the app itself, moved the app's volume: that's the new level, and the original goes back down.
    private void Follow()
    {
        if (!_down) return;
        foreach (var entry in _held)
        {
            if (!entry.Session.TryGet(out float level)) { _look = true; continue; }
            if (SavedVolumes.IsDown(level, entry.Level)) continue;
            _saved.Add([(entry.Session.Id, level)]);
            Interlocked.Increment(ref _changes);
            entry.Level = level;
            entry.Session.TrySet(SavedVolumes.DownLevel(level));
            Stats.VolumeChanges++;
        }
    }

    private void PutBack()
    {
        if (!_down) return;
        var done = new List<string>();
        foreach (var entry in _held)
        {
            // Windows only accepts a volume for an app that's open. The entry stays in the file, and pod puts it back when the app returns.
            if (!ProcessFamily.Running(entry.Session.ProcessId) || !entry.Session.TryGet(out float level)) continue;
            if (!SavedVolumes.IsDown(level, entry.Level) || entry.Session.TrySet(entry.Level)) done.Add(entry.Session.Id);
        }
        if (done.Count > 0) _saved.Remove(done);
    }

    // ---- The sound thread ----

    // Whether everything captured from now on is turned down. Checked for every bit of sound: multiplying a full-volume original would be a blast.
    private bool TurnedDown(ReadOnlySpan<float> sound, bool silent)
    {
        foreach (var entry in _held)
            if (!entry.Session.TryGet(out float level)) { _look = true; _wake.Set(); }
            else if (!SavedVolumes.IsDown(level, entry.Level)) { _wake.Set(); return false; }
        if (silent) return true;
        foreach (float s in sound) if (!(Math.Abs(s) <= LoudestTurnedDown)) { _look = true; _wake.Set(); return false; }
        return true;
    }

    // A new volume counts at once, but takes 30 to over 100 ms to reach the captured sound. Silent until it surely has.
    private bool Settled(float peak, uint frames)
    {
        int changes = Volatile.Read(ref _changes);
        if (changes != _changesSeen)
        {
            _changesSeen = changes; _quietPackets = 0;
            _holdFrom = Stats.Frames; _holdUntil = Stats.Frames + (long)(_rate * SettleSeconds);
            _before = _firstTime ? _recent : 0; _firstTime = false;
        }
        _recent = Math.Max(peak, _recent * (1 - frames / (0.1f * _rate)));
        if (Stats.Frames >= _holdUntil) return true;
        // When boost turns on, the sound drops to exactly 1 % at one moment. Seeing that for 30 ms means there's no need to wait longer.
        _quietPackets = _before > 0.0001f && peak > _before * 0.002f && peak < _before * 0.015f ? _quietPackets + 1 : 0;
        if (_quietPackets * frames < 0.03 * _rate) return false;
        _holdUntil = Stats.Frames;
        return true;
    }

    private void Play()
    {
        using var captured = new AutoResetEvent(false);
        using var played = new AutoResetEvent(false);
        IAudioClient? input = null, output = null; IAudioCaptureClient? capture = null; IAudioRenderClient? render = null;
        try
        {
            BoostAudio.MakeSoundThread();
            input = BoostAudio.OpenApp(_processId, _rate, captured.SafeWaitHandle.DangerousGetHandle());
            output = BoostAudio.OpenPlayback(_deviceId, _rate, played.SafeWaitHandle.DangerousGetHandle());
            capture = BoostAudio.Service<IAudioCaptureClient>(input);
            render = BoostAudio.Service<IAudioRenderClient>(output);
            BoostAudio.Check(output.GetBufferSize(out uint room), "playback size");
            uint lead = (uint)(Lead * _rate / 1000);
            float gain = 0, step = 1f / (0.02f * _rate); // 20 ms fades
            WriteSilence(render, lead);
            BoostAudio.Check(input.Start(), "start capture");
            BoostAudio.Check(output.Start(), "start playback");
            _started.Set();

            Stopwatch? ending = null; long fadedAt = -1;
            while (true)
            {
                if (_closing)
                {
                    ending ??= Stopwatch.StartNew();
                    if (gain == 0 && fadedAt < 0) fadedAt = ending.ElapsedMilliseconds;
                    // The faded sound still has to leave the queue.
                    if (fadedAt >= 0 && ending.ElapsedMilliseconds - fadedAt > 30 || ending.ElapsedMilliseconds > 300) break;
                }
                captured.WaitOne(20);
                BoostAudio.Check(capture.GetNextPacketSize(out uint waiting), "capture");
                for (; waiting > 0; BoostAudio.Check(capture.GetNextPacketSize(out waiting), "capture"))
                {
                    BoostAudio.Check(capture.GetBuffer(out nint data, out uint frames, out uint flags, out _, out _), "capture");
                    BoostAudio.Check(output.GetCurrentPadding(out uint queued), "playback queue");
                    // The first half second only settles the queue at the wanted length; nothing is heard from here yet.
                    bool settling = Stats.Frames < _rate / 2;
                    if (settling && queued > lead) { capture.ReleaseBuffer(frames); Stats.Frames += frames; continue; }
                    Measure(queued, flags);
                    if (!settling) KeepDelay(queued, frames);
                    if (GetStuckMs > 0) { WriteSilence(render, Math.Min((uint)(GetStuckMs * _rate / 1000), room - queued)); GetStuckMs = 0; BoostAudio.Check(output.GetCurrentPadding(out queued), "playback queue"); }
                    // Far too late: fade out, throw away the extra sound and fade back in.
                    if (queued * 1000.0 / _rate > TooLateMs) _skipping = true;
                    if (_skipping && gain == 0)
                    {
                        if (queued > lead) { capture.ReleaseBuffer(frames); Stats.Frames += frames; continue; }
                        _skipping = false; Stats.Skips++; _queueMs = Lead;
                    }
                    if (queued == 0) { if (!settling) Stats.RanDry++; WriteSilence(render, lead); queued = lead; }

                    var sound = new ReadOnlySpan<float>((void*)data, (int)frames * 2);
                    bool silent = (flags & BoostAudio.Silent) != 0;
                    float peak = 0;
                    if (!silent) foreach (float s in sound) peak = Math.Max(peak, Math.Abs(s));
                    if (peak > _peak) _peak = peak;

                    float target = 0;
                    if (_keepOriginal) target = settling ? 0 : _gain;
                    else if (_down)
                    {
                        bool wasHeard = gain > 0, settled = Settled(peak, frames), trusted = TurnedDown(sound, silent);
                        if (!trusted)
                        {
                            gain = 0;
                            if (settled) { Stats.Blocked++; _holdUntil = Stats.Frames + (long)(_rate * SettleSeconds); }
                        }
                        else if (settled)
                        {
                            target = _gain / SavedVolumes.TurnedDown;
                            if (!wasHeard && Stats.StartGapMs == 0) Stats.StartGapMs = (Stats.Frames - _holdFrom) * 1000.0 / _rate;
                        }
                    }
                    else _recent = Math.Max(peak, _recent * (1 - frames / (0.1f * _rate)));
                    if (settling || _skipping || _closing) target = 0;

                    float fade = Math.Max(step * Math.Max(target, gain), 1e-9f);
                    if (_ready.Length < frames * 2 + 8) _ready = new float[frames * 3 + 8];
                    int made = 0;
                    for (int i = 0; i < sound.Length; i += 2)
                    {
                        gain = gain < target ? Math.Min(gain + fade, target) : Math.Max(gain - fade, target);
                        _limiter.Next(silent ? 0 : sound[i] * gain, silent ? 0 : sound[i + 1] * gain, out float left, out float right);
                        made += _stretcher.Next(left, right, _ready.AsSpan(made * 2));
                    }
                    uint write = Math.Min((uint)made, room - queued);
                    if (write > 0)
                    {
                        BoostAudio.Check(render.GetBuffer(write, out nint destination), "play");
                        _ready.AsSpan(0, (int)write * 2).CopyTo(new Span<float>((void*)destination, (int)write * 2));
                        BoostAudio.Check(render.ReleaseBuffer(write, 0), "play");
                    }
                    capture.ReleaseBuffer(frames);
                    Stats.Frames += frames;
                    Stats.LimitedShare = _limiter.LimitedShare;
                }
            }
        }
        catch (Exception ex) { _problem ??= ex; _closing = true; _wake.Set(); }
        finally
        {
            input?.Stop(); output?.Stop();
            BoostAudio.Release(capture); BoostAudio.Release(render); BoostAudio.Release(input); BoostAudio.Release(output);
            _started.Set();
        }
    }

    // Capture and playback may run at slightly different speeds. Playing up to 0.1 % faster or slower keeps the queue, and so the delay, the same.
    private void KeepDelay(uint queued, uint frames)
    {
        _queueMs += (queued * 1000.0 / _rate - _queueMs) * Math.Min(1, frames / (2.0 * _rate));
        if (Stats.Frames < _nextCorrection) return;
        _nextCorrection = Stats.Frames + _rate / 2;
        Stats.Correction = Correct ? CorrectionFor(_queueMs) : 0;
        double wanted = PretendDrift + Stats.Correction;
        if (ForceSpeedSteps) wanted = _speed > 0 ? -0.0005 : 0.0005;
        if (Math.Abs(wanted - _speed) < 1e-6) return;
        _stretcher.Speed = 1 + wanted; _speed = wanted; Stats.SpeedChanges++;
    }

    internal static double CorrectionFor(double averageQueueMs) => Math.Clamp((averageQueueMs - Lead) * 0.0001, -MostCorrection, MostCorrection);

    private static void WriteSilence(IAudioRenderClient render, uint frames)
    {
        if (frames == 0) return;
        BoostAudio.Check(render.GetBuffer(frames, out _), "play");
        render.ReleaseBuffer(frames, BoostAudio.Silent);
    }

    private void Measure(uint queued, uint flags)
    {
        if (Stats.Frames < _rate) return; // Starting up doesn't count.
        double ms = queued * 1000.0 / _rate;
        Stats.WaitingMs = Stats.WaitingMs == 0 ? ms : Stats.WaitingMs * 0.999 + ms * 0.001;
        Stats.LowestWaitingMs = Math.Min(Stats.LowestWaitingMs, ms);
        Stats.HighestWaitingMs = Math.Max(Stats.HighestWaitingMs, ms);
        if ((flags & BoostAudio.Discontinuity) != 0) Stats.Gaps++;
    }
}
