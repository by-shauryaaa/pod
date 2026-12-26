using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AgyPet.Modules.Dictation;

public enum DictationPhase { Idle, Listening, Working, Done, Cancelled, NoSound, Problem, NotPasted, Copied }
// What became of the text: typed, put on the clipboard, or only offered.
public enum DictationOutcome { Pasted, Copied, Held }
public enum DictationProblem { None, MicrophoneBlocked, NoMicrophone, EngineFailed }

// Everything is raised on the thread that created the session. Each Start gets its own id, so late sound from an old one is ignored.
public interface IDictationMic
{
    int Start();
    // Hands over what is left, then calls done.
    void Stop(int id, Action done);
    void Discard(int id);
    event Action<int, float[]>? Heard;
    event Action<int, DictationProblem>? Failed;
}

public interface ISpeechEngine
{
    // Loads the model ahead of time. Never throws.
    void Prepare();
    Task<string> TranscribeAsync(float[] pcm, CancellationToken ct);
}

public sealed record DictationResult(string Text, TimeSpan Spoken, TimeSpan Waited, bool StoppedItself, float Clarity,
    // Only with KeepSound: everything that was heard, and the text of each part it was split into.
    float[]? Sound = null, string[]? Parts = null,
    // The words are probably wrong, so they are offered instead of pasted.
    bool TooFaint = false);

// One dictation from key press to text: which state it is in and how long each lasts. No Windows calls, so tests drive it with a fake clock.
public sealed class DictationSession
{
    // Keeps the last word whole. Sound arrives about 0.1 s late, and people let go while still saying the word, so listening
    // goes on for at least Tail, then until the voice has been quiet for TailQuiet, but never past LongestTail.
    public static readonly TimeSpan Tail = TimeSpan.FromMilliseconds(250), LongestTail = TimeSpan.FromMilliseconds(600);
    private const double TailQuiet = 0.12;
    public static readonly TimeSpan QuietClose = TimeSpan.FromMilliseconds(500);
    public static readonly TimeSpan ForgottenAfter = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan LongestRecording = TimeSpan.FromMinutes(10);

    private readonly Func<TimeSpan> _clock;
    private readonly IDictationMic _mic;
    private readonly ISpeechEngine _engine;
    private readonly DictationTrigger _trigger;
    private readonly SpeechGate _gate = new();
    private readonly List<float> _sound = new();
    private readonly List<Task<string>> _pieces = new();
    private readonly List<float> _whole = new(); // with KeepSound
    private CancellationTokenSource? _work;
    private int _micId;
    private readonly VoiceClarity _voice = new();
    private bool _micOpen, _stoppedItself, _heardSpeech, _tooFaint;
    private TimeSpan _began, _entered, _phaseSince, _finished, _lastSpeech;
    private TimeSpan? _stopMicAt;
    private long _samplesHeard;
    private float _clarity;
    private bool _delivering, _hovered;
    private float[]? _failedSound; // kept only while "Something went wrong" is offered

    public DictationSession(IDictationMic mic, ISpeechEngine engine, Func<TimeSpan> clock)
    {
        (_mic, _engine, _clock) = (mic, engine, clock);
        _trigger = new DictationTrigger(Act);
        _mic.Heard += OnHeard;
        _mic.Failed += OnMicFailed;
    }

    public DictationPhase Phase { get; private set; }
    public DictationProblem Problem { get; private set; }
    public TimeSpan InPhase => _clock() - _entered;
    // It ran out of time or heard nothing for too long, instead of you ending it.
    public bool StoppedItself => _stoppedItself;
    // The text went to the clipboard without anyone pressing Copy.
    public bool CopiedByItself { get; private set; }
    public bool IsHandsFree => _trigger.IsHandsFree;
    // Listening or working: Esc belongs to pod.
    public bool IsBusy => _trigger.IsActive || Phase == DictationPhase.Working && !_delivering;
    public float Level => Phase == DictationPhase.Listening ? _gate.Level : 0;
    public bool DoubleTap { get => _trigger.DoubleTap; set => _trigger.DoubleTap = value; }

    public bool KeepSound { get; set; }

    public event Action? Changed;
    // Puts the text where it belongs, and says how that went.
    public Func<DictationResult, Task<DictationOutcome>> Deliver { get; set; } = _ => Task.FromResult(DictationOutcome.Pasted);
    // Corrects the finished text. Whatever goes wrong there, the words as heard are still good.
    public Func<string, string> Fix { get; set; } = text => text;
    // The recording has ended and the words are being worked out.
    public event Action? Working;

    // When Tick next has something to do.
    public TimeSpan? Deadline
    {
        get
        {
            TimeSpan? phase = Phase switch
            {
                DictationPhase.Working => _stopMicAt,
                _ when _trigger.IsActive => null,
                DictationPhase.Done => _phaseSince + TimeSpan.FromSeconds(1.4),
                DictationPhase.Cancelled => _phaseSince + TimeSpan.FromSeconds(0.8),
                DictationPhase.Copied when !CopiedByItself => _phaseSince + TimeSpan.FromSeconds(1.6),
                // Nobody may be looking when it stopped by itself.
                DictationPhase.Copied => _phaseSince + TimeSpan.FromSeconds(_stoppedItself ? 30 : 4.5),
                _ when _hovered => null,
                DictationPhase.NoSound or DictationPhase.Problem => _phaseSince + TimeSpan.FromSeconds(6),
                DictationPhase.NotPasted => _phaseSince + TimeSpan.FromSeconds(30),
                _ => null
            };
            return _trigger.Deadline is { } t && (phase == null || t < phase) ? t : phase;
        }
    }

    // Presses while the text is being worked out are ignored, as in Wispr Flow.
    public void Press(TimeSpan at) { if (Phase != DictationPhase.Working) _trigger.Press(at); }
    public void Release(TimeSpan at) => _trigger.Release(at);
    public void ToggleHandsFree(TimeSpan at) { if (Phase != DictationPhase.Working) _trigger.ToggleHandsFree(at); }
    public void Click(TimeSpan at) => _trigger.Finish(at);

    // Pointing at the card holds it open, and its time starts again afterwards.
    // While listening: pod can barely hear you. Afterwards: that is why the text wasn't pasted.
    public bool IsFaint => Phase == DictationPhase.Listening ? _voice.IsFaint : Phase == DictationPhase.NotPasted && _tooFaint;

    public void SetHovered(bool hovered)
    {
        if (_hovered == hovered) return;
        _hovered = hovered;
        _phaseSince = _clock();
        Changed?.Invoke();
    }

    public void Copied() { if (Phase == DictationPhase.NotPasted) { CopiedByItself = false; Enter(DictationPhase.Copied); } }

    public void Cancel()
    {
        if (_trigger.IsActive) _trigger.Cancel();
        else if (Phase == DictationPhase.Working && !_delivering) Act(TriggerAction.Cancel);
    }

    // Again: the same recording if the engine failed, a new one otherwise.
    public void Retry(TimeSpan at)
    {
        if (Phase == DictationPhase.Problem && _failedSound is { } sound)
        {
            Begin(sound: sound);
            Enter(DictationPhase.Working);
            _finished = _clock();
            Working?.Invoke();
            _pieces.Add(_engine.TranscribeAsync(sound, _work!.Token));
            _ = CompleteAsync(_work.Token);
        }
        else ToggleHandsFree(at);
    }

    public void Tick(TimeSpan now)
    {
        _trigger.Tick(now);
        if (_stopMicAt is { } wait && now >= wait && now < _finished + LongestTail && _gate.QuietSeconds() < TailQuiet)
            _stopMicAt = now + TimeSpan.FromMilliseconds(30); // still talking
        else if (_stopMicAt is { } stop && now >= stop)
        {
            _stopMicAt = null;
            _micOpen = false;
            int id = _micId;
            _mic.Stop(id, () => { if (id == _micId && Phase == DictationPhase.Working) SendTheRest(); });
        }
        else if (Phase is DictationPhase.Done or DictationPhase.Cancelled or DictationPhase.NoSound or DictationPhase.Problem or DictationPhase.NotPasted or DictationPhase.Copied && Deadline is { } at && now >= at && !_trigger.IsActive)
        {
            _failedSound = null;
            Enter(DictationPhase.Idle);
        }
    }

    // Closes everything at once: the mod was switched off or pod was paused.
    public void Stop()
    {
        _trigger.Reset();
        CloseMic();
        _work?.Cancel();
        _failedSound = null;
        Clear();
        Enter(DictationPhase.Idle);
    }

    private void Act(TriggerAction action)
    {
        TimeSpan now = _clock();
        switch (action)
        {
            case TriggerAction.OpenMic:
                Begin();
                _began = _lastSpeech = now;
                _micId = _mic.Start();
                _micOpen = true;
                _engine.Prepare();
                break;
            case TriggerAction.Begin: Enter(DictationPhase.Listening); break;
            case TriggerAction.HandsFree: Changed?.Invoke(); break;
            case TriggerAction.Finish: FinishListening(now); break;
            case TriggerAction.Discard: CloseMic(); Clear(); break;
            case TriggerAction.Cancel: CloseMic(); _work?.Cancel(); Clear(); Enter(DictationPhase.Cancelled); break;
        }
    }

    private void Begin(float[]? sound = null)
    {
        _work?.Cancel();
        _work = new CancellationTokenSource();
        Clear();
        _failedSound = null;
        _stoppedItself = false;
        if (sound == null) { _tooFaint = false; return; }
        _sound.AddRange(sound);
        if (KeepSound) _whole.AddRange(sound);
        _samplesHeard = sound.Length;
    }

    private void FinishListening(TimeSpan now)
    {
        _finished = now;
        _stopMicAt = now + Tail;
        Enter(DictationPhase.Working);
        Working?.Invoke();
    }

    private void OnHeard(int id, float[] sound)
    {
        if (id != _micId || !(_micOpen || Phase == DictationPhase.Working)) return;
        _sound.AddRange(sound);
        if (KeepSound) _whole.AddRange(sound);
        _gate.Add(sound);
        _voice.Add(sound);
        _samplesHeard += sound.Length;
        if (Phase != DictationPhase.Listening) return;

        if (_gate.FindSplit() is > 0 and var cut && cut < _sound.Count)
        {
            float[] piece = _sound.GetRange(0, cut).ToArray();
            _sound.RemoveRange(0, cut);
            if (_gate.CutAt(cut)) { _heardSpeech = true; _pieces.Add(_engine.TranscribeAsync(piece, _work!.Token)); }
        }
        TimeSpan now = _clock();
        if (_gate.QuietSeconds() is { } quiet) _lastSpeech = now - TimeSpan.FromSeconds(quiet);
        bool forgotten = IsHandsFree && now - _lastSpeech >= ForgottenAfter;
        if (forgotten || now - _began >= LongestRecording)
        {
            _stoppedItself = true;
            _trigger.Finish(now);
        }
    }

    private void SendTheRest()
    {
        bool speech = _gate.MayHaveSpeech();
        (_clarity, _tooFaint) = (_voice.Times, _voice.WasTooFaint);
        if (!speech && !_heardSpeech)
        {
            // Held for a moment without a word: close quietly. Otherwise say that nothing was heard.
            bool brief = _finished - _began < QuietClose;
            Clear();
            Enter(brief ? DictationPhase.Idle : DictationPhase.NoSound);
            return;
        }
        if (speech) _pieces.Add(_engine.TranscribeAsync(_sound.ToArray(), _work!.Token));
        _ = CompleteAsync(_work!.Token);
    }

    private async Task CompleteAsync(CancellationToken ct)
    {
        try
        {
            string[] texts = await Task.WhenAll(_pieces);
            if (ct.IsCancellationRequested) return;
            string text = string.Join(" ", texts.Select(t => t.Trim()).Where(t => t.Length > 0));
            var spoken = TimeSpan.FromSeconds(_samplesHeard / (double)SpeechGate.SampleRate);
            float[]? whole = KeepSound ? _whole.ToArray() : null;
            Clear();
            if (text.Length == 0) { Enter(DictationPhase.NoSound); return; }
            try { text = Fix(text); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Correcting the text failed: {ex.GetType().Name}"); }
            if (text.Length == 0) { Enter(DictationPhase.Idle); return; } // only an "um"
            var result = new DictationResult(text, spoken, _clock() - _finished, _stoppedItself, _clarity, whole, whole == null ? null : texts, _tooFaint);
            _delivering = true; // too late for Esc: the text may already be there
            Changed?.Invoke();
            DictationOutcome outcome;
            try { outcome = await Deliver(result); }
            finally { _delivering = false; }
            if (ct.IsCancellationRequested) return;
            CopiedByItself = outcome == DictationOutcome.Copied;
            Enter(outcome switch { DictationOutcome.Pasted => DictationPhase.Done, DictationOutcome.Copied => DictationPhase.Copied, _ => DictationPhase.NotPasted });
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        catch (Exception)
        {
            // Only a recording that was still in one piece can be run again.
            _failedSound = _pieces.Count == 1 && _sound.Count > 0 ? _sound.ToArray() : null;
            Clear();
            Fail(DictationProblem.EngineFailed);
        }
    }

    private void OnMicFailed(int id, DictationProblem problem)
    {
        if (id != _micId || !_micOpen) return;
        _micOpen = false;
        _trigger.Reset();
        _work?.Cancel();
        Clear();
        Fail(problem);
    }

    private void Fail(DictationProblem problem) { Problem = problem; Enter(DictationPhase.Problem); }

    private void CloseMic()
    {
        _stopMicAt = null;
        if (!_micOpen) return;
        _micOpen = false;
        _mic.Discard(_micId);
    }

    private void Clear() { _sound.Clear(); _whole.Clear(); _gate.Reset(); _voice.Reset(); _pieces.Clear(); _samplesHeard = 0; _heardSpeech = false; }

    private void Enter(DictationPhase phase)
    {
        if (phase != DictationPhase.Problem) Problem = DictationProblem.None;
        _phaseSince = _entered = _clock();
        Phase = phase;
        Changed?.Invoke();
    }
}
