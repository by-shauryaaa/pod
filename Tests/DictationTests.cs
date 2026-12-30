using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgyPet.Config;
using AgyPet.Modules.Dictation;
using AgyPet.Modules.Dictation.Engine;

static partial class DictationTests
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Dictation: " + message); }
    static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    public static void Run()
    {
        ShortcutTests();
        MatcherTests();
        TriggerTests();
        GateTests();
        SessionTests();
        ProtocolTests().GetAwaiter().GetResult();
        SettingsTests();
        SetupTests();
        WordsTests();
        Meter();
        Motion();
        RecordingsTests();
        Music().GetAwaiter().GetResult();
        Console.WriteLine("Dictation shortcuts, key matching, hold and hands-free timing, silence and splitting, session states, moving icons, engine messages and settings tests passed.");
    }

    static void ShortcutTests()
    {
        foreach (string ok in new[] { "CapsLock", "F8", "F24", "Pause", "Scroll", "Insert", "Ctrl+Win", "Ctrl+Alt+Shift", "Ctrl+Shift+Space", "Alt+D", "Ctrl+F5", "Ctrl+Win+Space" })
        {
            Check(DictationShortcut.TryParse(ok, out var s, out string? error), $"{ok} is allowed ({error})");
            Check(DictationShortcut.TryParse(s.ToString(), out var again, out _) && again == s, $"{ok} survives being saved ({s})");
        }
        foreach (string bad in new[] { "", "A", "5", "D5", "Space", "Return", "Tab", "Back", "Left", "Escape", "Ctrl", "Win", "Shift", "F5", "F11", "Win+L", "Win+Space", "Shift+A",
            "Shift+CapsLock", "Ctrl+C", "Ctrl+V", "Alt+Tab", "Alt+F4", "Ctrl+Alt+Delete", "Ctrl+Alt+Shift+Win", "Ctrl+Alt+Shift+K", "Ctrl+A+B", "Nonsense" })
            Check(!DictationShortcut.TryParse(bad, out _, out string? error) && !string.IsNullOrEmpty(error), $"\"{bad}\" is refused with a reason");
    }

    static void MatcherTests()
    {
        const int caps = 0x14, space = 0x20, d = 0x44, lctrl = 0xA2, lalt = 0xA4, lwin = 0x5B;
        static ShortcutMatcher For(string s) { Check(DictationShortcut.TryParse(s, out var k, out _), s); return new ShortcutMatcher(k); }

        var m = For("CapsLock");
        Check(m.Handle(caps, true, KeyMods.None) == new KeyVerdict(true, KeySignal.Press), "Caps Lock down is ours");
        Check(m.Handle(caps, true, KeyMods.None) == new KeyVerdict(true, KeySignal.None), "auto-repeat is swallowed and says nothing");
        Check(m.Handle(d, true, KeyMods.None) == default, "other keys pass while talking");
        Check(m.Handle(caps, false, KeyMods.None) == new KeyVerdict(true, KeySignal.Release), "Caps Lock up is ours");
        Check(m.Handle(caps, true, KeyMods.Shift) == default && m.Handle(caps, false, KeyMods.None) == default, "Shift + Caps Lock switches capitals, even if Shift comes up first");
        Check(m.Handle(caps, true, KeyMods.None, () => true) == default && m.Handle(caps, true, KeyMods.None) == default && m.Handle(caps, false, KeyMods.None) == default, "a full-screen game keeps the whole key press");
        Check(m.Handle(caps, true, KeyMods.None).Signal == KeySignal.Press, "and the next press is ours again");

        m = For("Alt+D");
        Check(m.Handle(d, true, KeyMods.None) == default && m.Handle(d, false, KeyMods.None) == default, "D alone types d");
        Check(m.Handle(d, true, KeyMods.Alt | KeyMods.Ctrl) == default && m.Handle(d, false, KeyMods.Alt) == default, "extra modifiers don't match");
        Check(m.Handle(d, true, KeyMods.Alt) == new KeyVerdict(true, KeySignal.Press, true), "Alt + D starts, and stops the menu bar opening");
        Check(m.Handle(lalt, false, KeyMods.Alt) == new KeyVerdict(false, KeySignal.Release), "letting go of Alt first counts");
        Check(m.Handle(d, true, KeyMods.None) == new KeyVerdict(true, KeySignal.None) && m.Handle(d, false, KeyMods.None) == new KeyVerdict(true, KeySignal.None), "and the D still held isn't typed");
        Check(m.Handle(d, true, KeyMods.None) == default, "then D is a letter again");

        m = For("Ctrl+Win");
        Check(m.Handle(lctrl, true, KeyMods.None) == default, "Ctrl alone does nothing");
        Check(m.Handle(lwin, true, KeyMods.Ctrl) == new KeyVerdict(false, KeySignal.Press, true), "Ctrl + Win starts, and stops the Start menu opening");
        Check(m.Handle(lwin, true, KeyMods.Ctrl | KeyMods.Win) == default, "auto-repeat says nothing");
        Check(m.Handle(d, true, KeyMods.Ctrl | KeyMods.Win) == new KeyVerdict(false, KeySignal.Interrupt), "Ctrl + Win + D belongs to Windows");
        Check(m.Handle(lctrl, false, KeyMods.Ctrl | KeyMods.Win) == default && m.Handle(lwin, false, KeyMods.Win) == default, "nothing more after that");
        Check(m.Handle(lwin, true, KeyMods.None) == default && m.Handle(lctrl, true, KeyMods.Win).Signal == KeySignal.Press && m.Handle(lwin, false, KeyMods.Ctrl | KeyMods.Win).Signal == KeySignal.Release, "either order works");

        m = For("Ctrl+Shift+Space");
        Check(m.Handle(space, true, KeyMods.Ctrl | KeyMods.Shift) == new KeyVerdict(true, KeySignal.Press), "no mask needed without Alt or Win");
    }

    static void TriggerTests()
    {
        var acts = new List<TriggerAction>();
        DictationTrigger New(bool doubleTap = true) { acts.Clear(); return new DictationTrigger(acts.Add) { DoubleTap = doubleTap }; }
        void Expect(string what, params TriggerAction[] want) { Check(acts.SequenceEqual(want), $"{what}: got {string.Join(", ", acts)}"); acts.Clear(); }

        var t = New();
        t.Press(Ms(0)); Expect("key down opens the microphone at once", TriggerAction.OpenMic);
        t.Tick(Ms(199)); Expect("not a hold yet");
        t.Tick(Ms(200)); Expect("a hold at 0.2 s", TriggerAction.Begin);
        t.Release(Ms(900)); Expect("letting go finishes", TriggerAction.Finish);
        Check(!t.IsActive && t.Deadline == null, "back to rest");

        t = New(); t.Press(Ms(0)); t.Release(Ms(199)); acts.Clear();
        t.Tick(Ms(499)); Expect("a tap waits for a second one");
        t.Tick(Ms(500)); Expect("a single tap does nothing", TriggerAction.Discard);

        t = New(); t.Press(Ms(0)); t.Release(Ms(250)); Expect("a late timer still counts as a hold", TriggerAction.OpenMic, TriggerAction.Begin, TriggerAction.Finish);

        t = New(); t.Press(Ms(0)); t.Release(Ms(80)); t.Press(Ms(499)); Expect("second tap in time", TriggerAction.OpenMic, TriggerAction.Begin);
        t.Release(Ms(798)); Expect("goes hands-free", TriggerAction.HandsFree);
        Check(t.IsHandsFree, "hands-free");
        t.Press(Ms(1297)); Expect("a quick third tap cancels", TriggerAction.Cancel);
        t.Release(Ms(1350)); Expect("its release says nothing");

        t = New(); t.Press(Ms(0)); t.Release(Ms(80)); t.Press(Ms(300)); t.Release(Ms(380)); acts.Clear();
        t.Press(Ms(880)); Expect("from 0.5 s on, one press finishes", TriggerAction.Finish);

        t = New(); t.Press(Ms(0)); t.Release(Ms(80)); t.Press(Ms(300)); acts.Clear(); t.Release(Ms(600)); Expect("a second tap held 0.3 s is a hold", TriggerAction.Finish);
        t = New(); t.Press(Ms(0)); t.Release(Ms(80)); t.Press(Ms(500)); Expect("too late for a double tap: a new first tap", TriggerAction.OpenMic, TriggerAction.Discard, TriggerAction.OpenMic);
        t = New(doubleTap: false); t.Press(Ms(0)); t.Release(Ms(100)); Expect("with double-tap off, a tap ends at once", TriggerAction.OpenMic, TriggerAction.Discard);

        t = New(); t.ToggleHandsFree(Ms(0)); Expect("one press of the hands-free shortcut starts", TriggerAction.OpenMic, TriggerAction.Begin);
        t.ToggleHandsFree(Ms(5000)); Expect("one press stops", TriggerAction.Finish);
        t = New(); t.ToggleHandsFree(Ms(0)); acts.Clear(); t.Finish(Ms(100)); Expect("a click on the card never cancels", TriggerAction.Finish);

        t = New(); t.Press(Ms(0)); acts.Clear(); t.Cancel(); Expect("Esc before the card shows is silent", TriggerAction.Discard);
        t = New(); t.Press(Ms(0)); t.Tick(Ms(200)); acts.Clear(); t.Cancel(); Expect("Esc while holding cancels", TriggerAction.Cancel);
        t.Release(Ms(400)); Expect("and the release says nothing");
    }

    static readonly Random Rng = new(7);
    static float[] Sound(double seconds, double volume)
    {
        var s = new float[(int)(seconds * SpeechGate.SampleRate)];
        // Speech rises and falls several times a second; a room's hiss stays level.
        for (int i = 0; i < s.Length; i++) s[i] = (float)((Rng.NextDouble() * 2 - 1) * (0.002 + volume * Math.Pow(Math.Sin(i * Math.PI / 4000), 2)));
        return s;
    }
    static float[] Quiet(double seconds) => Sound(seconds, 0);

    static void GateTests()
    {
        static SpeechGate Of(params float[][] parts) { var g = new SpeechGate(); foreach (var p in parts) g.Add(p); return g; }
        Check(!Of().MayHaveSpeech() && !Of(new float[16000]).MayHaveSpeech() && !Of(Quiet(3)).MayHaveSpeech(), "nothing, silence and hiss aren't speech");
        Check(Of(Sound(1, .3)).MayHaveSpeech() && Of(Sound(.3, .3)).MayHaveSpeech(), "speech is, however short");
        Check(Of(Quiet(1), Sound(1, .02), Quiet(1)).MayHaveSpeech(), "so is speech into a very quiet microphone");
        VoiceClarity Voice(params float[][] sound) { var v = new VoiceClarity(); foreach (var x in sound) v.Add(x); return v; }
        Check(Voice().Times == 0 && !Voice().WasTooFaint, "nothing heard isn't faint");
        Check(Voice(Quiet(1), Sound(8, .3)) is { Times: > 20, WasTooFaint: false, IsFaint: false }, "a clear voice");
        Check(Voice(Quiet(1), Sound(8, .0018)) is { WasTooFaint: true, IsFaint: true }, "a faint voice is noticed");
        Check(Voice(Quiet(1), Sound(8, .006)) is { Times: > 3 and < 5, WasTooFaint: false, IsFaint: false }, "a normal voice at a laptop's own microphone isn't faint");
        Check(Voice(Quiet(.3), Sound(2.5, .0018)) is { WasTooFaint: false, IsFaint: false }, "a short one isn't judged");
        Check(Voice(Quiet(1), Sound(8, .0018), Sound(3, .3)) is { WasTooFaint: false, IsFaint: false }, "speaking up helps");
        Check(Voice(Quiet(1), Sound(5, .3), Quiet(120)) is { WasTooFaint: false, IsFaint: false }, "a long silence doesn't make a clear voice faint");
        Check(Voice(Quiet(2), Sound(.2, .9), Quiet(1), Sound(12, .0018)) is { WasTooFaint: true, IsFaint: true }, "a thump doesn't make a faint voice clear");
        Check(!Voice(Quiet(20)).IsFaint, "a silent room isn't a faint voice");

        Check(Of(Sound(10, .3), Quiet(2), Sound(2, .3)).FindSplit() == 0, "nothing under 15 s is cut");
        Check(Of(Sound(20, .3)).FindSplit() == 0, "no cut without a pause");
        Check(Of(Sound(12, .3), Quiet(.6), Sound(6, .3)).FindSplit() == 0, "a short pause isn't enough");
        var gate = Of(Sound(12, .3), Quiet(1.4), Sound(4, .3));
        double cut = gate.FindSplit() / 16000.0;
        Check(cut is > 12.2 and < 13.3, $"cuts in the middle of a long pause (at {cut:F2} s)");
        Check(gate.CutAt(gate.FindSplit()) && gate.FindSplit() == 0 && gate.MayHaveSpeech(), "and carries on with the rest");
        cut = Of(Sound(70, .3)).FindSplit() / 16000.0;
        Check(cut is > 30 and <= 70, "someone who never pauses is cut after a minute anyway");

        gate = Of(Sound(15, .3), Quiet(2));
        Check(Math.Abs(gate.QuietSeconds()!.Value - 2) < .2, "counts the quiet at the end");
        gate.CutAt(gate.FindSplit());
        gate.Add(Quiet(16));
        Check(!gate.MayHaveSpeech() && gate.QuietSeconds() == null, "after speech, hiss alone is still quiet");
    }

    sealed class FakeMic : IDictationMic
    {
        public int Id, Stops, Discards;
        public float[]? Tail;
        public int Start() => ++Id;
        public void Stop(int id, Action done) { Stops++; if (Tail != null) Heard?.Invoke(id, Tail); done(); }
        public void Discard(int id) => Discards++;
        public event Action<int, float[]>? Heard;
        public event Action<int, DictationProblem>? Failed;
        public void Say(float[] s) => Heard?.Invoke(Id, s);
        public void SayAs(int id, float[] s) => Heard?.Invoke(id, s);
        public void Fail(DictationProblem p) => Failed?.Invoke(Id, p);
    }

    sealed class FakeEngine : ISpeechEngine
    {
        public int Prepared;
        public readonly List<(float[] Pcm, CancellationToken Ct, TaskCompletionSource<string> Answer)> Asked = new();
        public void Prepare() => Prepared++;
        public Task<string> TranscribeAsync(float[] pcm, CancellationToken ct) { var a = new TaskCompletionSource<string>(); Asked.Add((pcm, ct, a)); return a.Task; }
    }

    static void SessionTests()
    {
        TimeSpan now = default;
        FakeMic mic = null!; FakeEngine engine = null!; DictationSession s = null!; List<DictationResult> texts = null!; TaskCompletionSource<DictationOutcome>? delivery = null;
        void New() { now = Ms(1000); mic = new(); engine = new(); texts = new(); s = new(mic, engine, () => now); s.Deliver = r => { texts.Add(r); return delivery?.Task ?? Task.FromResult(DictationOutcome.Pasted); }; delivery = null; }
        void At(double ms) { now = Ms(1000 + ms); s.Tick(now); }
        void Hold(double ms, params float[][] sound) { s.Press(now); At(200); foreach (var x in sound) mic.Say(x); At(ms); s.Release(now); now += DictationSession.LongestTail; s.Tick(now); }

        New(); s.Fix = text => text.Replace("Um.", ""); Hold(1500, Sound(1, .3)); engine.Asked[0].Answer.SetResult("Um.");
        Check(texts.Count == 0 && s.Phase == DictationPhase.Idle, "only an \"um\": closes without pasting anything");
        New(); s.Fix = _ => throw new InvalidOperationException(); Hold(1500, Sound(1, .3)); engine.Asked[0].Answer.SetResult("Hello there.");
        Check(texts.Single().Text == "Hello there." && s.Phase == DictationPhase.Done, "if correcting fails, the words arrive as heard");

        New(); s.Press(now);
        Check(mic.Id == 1 && engine.Prepared == 1 && s.Phase == DictationPhase.Idle && s.IsBusy, "key down opens the microphone and loads the model, showing nothing");
        At(200); Check(s.Phase == DictationPhase.Listening, "the card appears at 0.2 s");
        mic.Say(Sound(1, .3)); At(1500); s.Release(now);
        Check(s.Phase == DictationPhase.Working && mic.Stops == 0, "keeps recording just after letting go");
        At(1750); Check(mic.Stops == 0, "and for longer while the voice goes on");
        mic.Tail = Sound(.1, .3); At(2100);
        Check(mic.Stops == 1 && engine.Asked.Count == 1 && engine.Asked[0].Pcm.Length == 17600, "the last word is included");
        s.Press(now); Check(mic.Id == 1, "presses while working are ignored");
        now += Ms(300); engine.Asked[0].Answer.SetResult(" Hello there. ");
        Check(texts.Single() is { Text: "Hello there.", StoppedItself: false } r && r.Spoken == Ms(1100) && r.Waited == Ms(900), "the text arrives, trimmed and timed");
        Check(s.Phase == DictationPhase.Done && !s.IsBusy, "done");
        now += Ms(1399); s.Tick(now); Check(s.Phase == DictationPhase.Done, "stays 1.4 s");
        now += Ms(1); s.Tick(now); Check(s.Phase == DictationPhase.Idle && s.Deadline == null, "then rests with no timer");

        New(); s.Press(now); At(200); mic.Say(Sound(1, .3)); mic.Say(Quiet(.3)); At(1500); s.Release(now);
        At(1749); Check(mic.Stops == 0, "not before 0.25 s"); At(1750); Check(mic.Stops == 1, "no extra wait when you had already finished");
        New(); s.Press(now); At(200); mic.Say(Sound(1, .3)); At(1500); s.Release(now); mic.Say(Sound(.25, .3)); At(1750);
        Check(mic.Stops == 0, "a word still being said is waited for"); mic.Say(Quiet(.15)); At(1850); Check(mic.Stops == 1, "but only until it ends");

        New(); s.Press(now); At(50); s.Release(now); At(500);
        Check(mic.Discards == 1 && s.Phase == DictationPhase.Idle && engine.Asked.Count == 0, "a stray tap leaves no trace");
        New(); Hold(400, Quiet(.4)); Check(s.Phase == DictationPhase.Idle && engine.Asked.Count == 0, "a brief hold without a word closes quietly");
        New(); Hold(2000, Quiet(2)); Check(s.Phase == DictationPhase.NoSound && engine.Asked.Count == 0, "a long one says nothing was heard");
        s.Retry(now); Check(s is { Phase: DictationPhase.Listening, IsHandsFree: true } && mic.Id == 2, "Retry listens with nothing held");
        New(); Hold(2000, Sound(2, .3)); engine.Asked[0].Answer.SetResult(" "); Check(s.Phase == DictationPhase.NoSound && texts.Count == 0, "no words is no sound too");

        New(); s.Press(now); At(200); mic.Say(Sound(1, .3)); s.Cancel();
        Check(s.Phase == DictationPhase.Cancelled && mic.Discards == 1, "Esc while talking cancels");
        New(); Hold(1000, Sound(1, .3)); s.Cancel();
        Check(s.Phase == DictationPhase.Cancelled && engine.Asked[0].Ct.IsCancellationRequested, "Esc while working cancels");
        engine.Asked[0].Answer.SetResult("too late"); Check(texts.Count == 0 && s.Phase == DictationPhase.Cancelled, "and a late answer is dropped");

        New(); s.Press(now); At(200); mic.Say(Sound(.5, .3)); s.Cancel(); s.Press(now); now += Ms(200); s.Tick(now);
        mic.SayAs(1, Sound(5, .3)); mic.Say(Sound(1, .3)); now += Ms(800); s.Release(now); now += DictationSession.LongestTail; s.Tick(now);
        Check(engine.Asked.Single().Pcm.Length == 16000, "sound from an old recording never leaks into a new one");

        New(); s.Press(now); At(200); mic.Fail(DictationProblem.MicrophoneBlocked);
        Check(s is { Phase: DictationPhase.Problem, Problem: DictationProblem.MicrophoneBlocked, IsBusy: false }, "a blocked microphone is named");
        New(); Hold(1000, Sound(1, .3)); engine.Asked[0].Answer.SetException(new IOException("gone"));
        Check(s is { Phase: DictationPhase.Problem, Problem: DictationProblem.EngineFailed }, "an engine failure is named");
        s.Retry(now); Check(engine.Asked.Count == 2 && engine.Asked[1].Pcm.SequenceEqual(engine.Asked[0].Pcm) && s.Phase == DictationPhase.Working && mic.Id == 1, "Retry reuses the recording");
        engine.Asked[1].Answer.SetException(new IOException("again")); s.Retry(now); Check(engine.Asked.Count == 3, "as often as needed");
        engine.Asked[2].Answer.SetResult("Saved."); Check(texts.Single().Text == "Saved.", "and nothing is lost");

        New(); s.ToggleHandsFree(now); mic.Say(Sound(16, .3)); mic.Say(Quiet(1.5)); mic.Say(Sound(3, .3));
        Check(engine.Asked.Count == 1 && s.Phase == DictationPhase.Listening, "a long recording is worked on during pauses");
        At(20000); s.Click(now); At(20600); Check(engine.Asked.Count == 2 && engine.Asked.Sum(a => a.Pcm.Length) == 16000 * 41 / 2, "no sound is lost at the cut");
        engine.Asked[1].Answer.SetResult("Second."); Check(texts.Count == 0, "waits for every piece");
        engine.Asked[0].Answer.SetResult("First."); Check(texts.Single().Text == "First. Second.", "and keeps them in order");

        void Long(float[] end) { New(); s.ToggleHandsFree(now); mic.Say(Sound(16, .3)); mic.Say(Quiet(1.5)); mic.Say(end); At(20000); s.Click(now); At(20600); }
        Long(Sound(3, .3)); engine.Asked[0].Answer.SetResult("First."); engine.Asked[1].Answer.SetException(new IOException("gone")); s.Retry(now);
        Check(engine.Asked.Count == 3 && engine.Asked[2].Pcm.SequenceEqual(engine.Asked[1].Pcm) && s.Phase == DictationPhase.Working && mic.Id == 1, "Retry on a long recording only redoes the part that failed");
        engine.Asked[2].Answer.SetResult("Second."); Check(texts.Single() is { Text: "First. Second." } l && l.Spoken == Ms(20500), "and still delivers all of it");
        Long(Sound(3, .3)); engine.Asked[0].Answer.SetException(new IOException("gone")); engine.Asked[1].Answer.SetException(new IOException("gone")); s.Retry(now);
        engine.Asked[3].Answer.SetResult("Second."); engine.Asked[2].Answer.SetResult("First."); Check(texts.Single().Text == "First. Second.", "in order when every part failed");
        Long(Quiet(3)); engine.Asked[0].Answer.SetException(new IOException("gone")); s.Retry(now);
        Check(engine.Asked.Count == 2 && engine.Asked[1].Pcm.SequenceEqual(engine.Asked[0].Pcm), "Retry redoes the words, not the quiet after them");
        New(); s.Deliver = _ => throw new IOException("typing"); Hold(1000, Sound(1, .3)); engine.Asked[0].Answer.SetResult("Hi."); s.Retry(now);
        Check(engine.Asked.Count == 1 && s.Phase == DictationPhase.Listening, "if typing failed, Retry listens again");
        Long(Sound(3, .3)); engine.Asked[0].Answer.SetResult("Old."); engine.Asked[1].Answer.SetException(new IOException("gone"));
        now += Ms(6000); s.Tick(now); Check(s.Phase == DictationPhase.Idle, "an unused Retry goes away");
        s.Press(now); now += Ms(200); s.Tick(now); mic.Say(Sound(1, .3)); now += Ms(800); s.Release(now); now += DictationSession.LongestTail; s.Tick(now); engine.Asked[2].Answer.SetResult("New."); Check(texts.Single().Text == "New.", "and its recording never reaches the next one");

        New(); Hold(9000, Quiet(1), Sound(8, .0018)); Check(engine.Asked.Count == 1, "a faint voice still goes to the model");
        bool? told = null; s.Deliver = r => { told = r.TooFaint; return Task.FromResult(r.TooFaint ? DictationOutcome.Held : DictationOutcome.Pasted); };
        engine.Asked[0].Answer.SetResult("We are idiots."); Check(told == true && s is { Phase: DictationPhase.NotPasted, IsFaint: true }, "but is held back, saying why");
        s.Copied(); Check(s is { Phase: DictationPhase.Copied, IsFaint: false }, "and can be copied");
        now += Ms(1600); s.Tick(now); s.Press(now); now += Ms(200); s.Tick(now); mic.Say(Quiet(1)); mic.Say(Sound(8, .0018)); Check(s is { Phase: DictationPhase.Listening, IsFaint: true }, "you are told while talking");
        mic.Say(Sound(3, .3)); Check(!s.IsFaint, "until you speak up"); now += Ms(12000); s.Release(now); now += DictationSession.LongestTail; s.Tick(now);
        engine.Asked[1].Answer.SetResult("Clear."); Check(told == false && s.Phase == DictationPhase.Done, "and then it is pasted");

        New(); s.ToggleHandsFree(now); mic.Say(Sound(5, .3)); int asked = 0;
        for (int i = 1; i <= 130 && s.Phase == DictationPhase.Listening; i++) { now = Ms(1000 + 5000 + i * 1000); mic.Say(Quiet(1)); asked = i; }
        Check(s.Phase == DictationPhase.Working && asked is >= 118 and <= 122, $"a forgotten one stops after 2 minutes of quiet (after {asked} s)");
        now += DictationSession.Tail; s.Tick(now); foreach (var a in engine.Asked.ToList()) a.Answer.TrySetResult("Words.");
        Check(engine.Asked.Count == 1 && texts.Single() is { Text: "Words.", StoppedItself: true }, "keeps the words, never sends the silence, and says it stopped itself");

        New(); delivery = new(); int working = 0; s.Working += () => working++;
        Hold(1000, Sound(1, .3)); engine.Asked[0].Answer.SetResult("Text.");
        Check(s is { Phase: DictationPhase.Working, IsBusy: false } && working == 1, "while pasting it still looks busy, but Esc belongs to the app again");
        s.Cancel(); Check(s.Phase == DictationPhase.Working, "and it's too late to cancel");
        delivery.SetResult(DictationOutcome.Held); Check(s.Phase == DictationPhase.NotPasted, "nowhere to paste offers a copy");
        now += TimeSpan.FromSeconds(29.9); s.Tick(now); Check(s.Phase == DictationPhase.NotPasted, "for 30 s");
        s.SetHovered(true); now += TimeSpan.FromSeconds(90); s.Tick(now); Check(s.Phase == DictationPhase.NotPasted && s.Deadline == null, "longer while pointing at it");
        s.SetHovered(false); s.Copied(); Check(s is { Phase: DictationPhase.Copied, CopiedByItself: false }, "copied");
        now += Ms(1600); s.Tick(now); Check(s.Phase == DictationPhase.Idle, "then it leaves");
        s.Copied(); Check(s.Phase == DictationPhase.Idle, "a late copy changes nothing");
        New(); s.Deliver = _ => Task.FromResult(DictationOutcome.Copied); Hold(1000, Sound(1, .3)); engine.Asked[0].Answer.SetResult("Text.");
        Check(s is { Phase: DictationPhase.Copied, CopiedByItself: true }, "copied without being asked"); now += Ms(4400); s.Tick(now); Check(s.Phase == DictationPhase.Copied, "it says so long enough to read");
        now += Ms(100); s.Tick(now); Check(s.Phase == DictationPhase.Idle, "and then leaves");

        New(); s.Press(now); At(200); mic.Say(Sound(1, .3)); s.Stop(); Check(s.Phase == DictationPhase.Idle && mic.Discards == 1 && s.Deadline == null, "switching the mod off ends everything");
    }

    static async Task ProtocolTests()
    {
        using var pipe = new MemoryStream();
        EngineProtocol.Write(pipe, EngineMessage.Transcribe, 42, new byte[] { 1, 2, 3 });
        EngineProtocol.Write(pipe, EngineMessage.Cancel, 43, default);
        long whole = pipe.Length;
        pipe.Position = 0;
        Check(await EngineProtocol.ReadAsync(pipe) is { Kind: EngineMessage.Transcribe, Id: 42, Body: [1, 2, 3] }, "messages arrive whole");
        Check(await EngineProtocol.ReadAsync(pipe) is { Kind: EngineMessage.Cancel, Id: 43, Body.Length: 0 }, "and empty");
        Check(await EngineProtocol.ReadAsync(pipe) == null, "the end means the other side has gone");
        pipe.SetLength(whole - 9 - 1); pipe.Position = 0;
        Check(await EngineProtocol.ReadAsync(pipe) == null, "so does half a message");
    }

    // Needs the engine and the model, so it isn't part of the normal run: --dictation-engine <AgyPet.exe> <16 kHz mono wav>
    public static async Task EngineAsync(string exe, string wav)
    {
        float[] pcm = ReadWav(wav);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        async Task<string> Timed(string what, Task<string> task) { watch.Restart(); string text = await task; Console.WriteLine($"{what}: {watch.Elapsed.TotalSeconds:F2} s, {text.Length} characters"); return text; }
        static bool Alive(int id) { try { return !System.Diagnostics.Process.GetProcessById(id).HasExited; } catch (ArgumentException) { return false; } }

        using var engine = new EngineClient(() => ModelStore.Find(Model), TimeSpan.FromSeconds(2), () => new System.Diagnostics.ProcessStartInfo(exe, EngineProtocol.Command));
        string first = await Timed("cold, with loading", engine.TranscribeAsync(pcm, default));
        Check(first.Length > 0, "the engine hears words");
        Check(await Timed("warm", engine.TranscribeAsync(pcm, default)) == first, "same sound, same words");

        int before = engine.ProcessId!.Value;
        var interrupted = engine.TranscribeAsync(pcm, default);
        await Task.Delay(100);
        Check(!interrupted.IsCompleted, "still working when it's killed");
        System.Diagnostics.Process.GetProcessById(before).Kill();
        Check(await Timed("killed mid-sentence, then recovered", interrupted) == first && engine.ProcessId != before, "a killed engine comes back without losing the recording");

        using (var cts = new CancellationTokenSource())
        {
            var cancelled = engine.TranscribeAsync(pcm, cts.Token);
            await Task.Delay(100);
            cts.Cancel();
            watch.Restart();
            await engine.TranscribeAsync(new float[1600], default);
            Console.WriteLine($"engine free again {watch.Elapsed.TotalSeconds:F2} s after a cancel");
            bool threw = false;
            try { await cancelled; } catch (OperationCanceledException) { threw = true; }
            Check(threw && await Timed("next one after a cancel", engine.TranscribeAsync(pcm, default)) == first, "cancelling stops one and leaves the next alone");
        }

        // A quiet microphone: 4% of full volume.
        float scale = .04f / pcm.Max(Math.Abs);
        Check(await Timed("very quiet recording", engine.TranscribeAsync(pcm.Select(s => s * scale).ToArray(), default)) == first, "a quiet microphone gives the same words");

        int idle = engine.ProcessId!.Value;
        await Task.Delay(3000);
        Check(engine.ProcessId == null && !Alive(idle), "closes when unused");
        Check(await Timed("after closing", engine.TranscribeAsync(pcm, default)) == first, "and starts again when needed");
        int last = engine.ProcessId!.Value;
        engine.Dispose();
        await Task.Delay(500);
        Check(!Alive(last), "nothing is left running");
        Console.WriteLine("Dictation engine tests passed.");
    }

    // Does cutting a long recording change the words? --dictation-split <AgyPet.exe> <long 16 kHz mono wav>
    public static async Task SplitAsync(string exe, string wav)
    {
        float[] pcm = ReadWav(wav);
        using var engine = new EngineClient(() => ModelStore.Find(Model), TimeSpan.FromMinutes(1), () => new System.Diagnostics.ProcessStartInfo(exe, EngineProtocol.Command));
        static string[] Words(string s) => s.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('.', ',', '?', '!')).ToArray();
        string[] whole = Words(await engine.TranscribeAsync(pcm, default));

        var gate = new SpeechGate();
        var texts = new List<string>();
        var lengths = new List<double>();
        int start = 0;
        for (int i = 0; i < pcm.Length; i += 800)
        {
            gate.Add(pcm.AsSpan(i, Math.Min(800, pcm.Length - i)));
            if (gate.FindSplit() is not (> 0 and var cut)) continue;
            if (gate.CutAt(cut)) texts.Add(await engine.TranscribeAsync(pcm[start..(start + cut)], default));
            lengths.Add(cut / 16000.0);
            start += cut;
        }
        var watch = System.Diagnostics.Stopwatch.StartNew();
        texts.Add(await engine.TranscribeAsync(pcm[start..], default));
        lengths.Add((pcm.Length - start) / 16000.0);
        string[] parts = Words(string.Join(" ", texts));

        var row = Enumerable.Range(0, parts.Length + 1).ToArray();
        for (int i = 1; i <= whole.Length; i++)
            for (int j = 1, corner = row[0], _ = row[0] = i; j <= parts.Length; j++)
                (corner, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, corner + (whole[i - 1] == parts[j - 1] ? 0 : 1)));
        Console.WriteLine($"{pcm.Length / 16000.0:F0} s cut into {string.Join(", ", lengths.Select(l => l.ToString("F0")))} s. {row[^1]} of {whole.Length} words differ. Left to do when you stop: {watch.Elapsed.TotalSeconds:F2} s");
    }

    static float[] ReadWav(string wav)
    {
        byte[] file = File.ReadAllBytes(wav);
        int data = file.AsSpan().IndexOf("data"u8) + 8;
        bool floats = BitConverter.ToUInt16(file, 20) == 3;
        var pcm = new float[(file.Length - data) / (floats ? 4 : 2)];
        for (int i = 0; i < pcm.Length; i++) pcm[i] = floats ? BitConverter.ToSingle(file, data + i * 4) : BitConverter.ToInt16(file, data + i * 2) / 32768f;
        return pcm;
    }

    // "Says" the same sentence each time it is opened, all at once.
    sealed class RecordedMic(float[] pcm, Action<Action> post) : IDictationMic
    {
        public float[] Says = pcm;
        private int _id;
        public int Start() { int id = ++_id; post(() => Heard?.Invoke(id, Says)); return id; }
        public void Stop(int id, Action done) => post(done);
        public void Discard(int id) { }
        public event Action<int, float[]>? Heard;
        public event Action<int, DictationProblem>? Failed { add { } remove { } }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, nuint extra);

    // The whole path with real key presses, on F24 because nothing else uses it: --ui-dictation <AgyPet.exe> <16 kHz mono wav>
    public static void Ui(string exe, string wav, Func<AgyPet.MainWindow> createPod)
    {
        const byte f24 = 0x87, esc = 0x1B;
        // Whoever is typing on this PC meanwhile may be holding Shift, and Shift + the shortcut is rightly something else.
        static void Down(byte k) { Until(() => !AgyPet.Native.KeySender.AnyModifierDown(), 10000); keybd_event(k, 0, 0, 0); }
        static void Up(byte k) => keybd_event(k, 0, 2, 0);
        static void Pump(double ms)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = Ms(ms) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }
        static bool Until(Func<bool> done, double ms) { var w = System.Diagnostics.Stopwatch.StartNew(); while (!done() && w.ElapsedMilliseconds < ms) Pump(10); return done(); }

        float[] pcm = ReadWav(wav);
        var module = (DictationModule)AgyPet.Modules.ModuleRegistry.Get(DictationModule.ModuleId)!;
        var results = new List<DictationResult>();
        module.TextReady += results.Add;
        var outcome = AgyPet.Native.PasteResult.Pasted;
        int pastes = 0; RecordedMic said = null!;
        module.PasteInstead = _ => { pastes++; return outcome; }; // the window in front belongs to whoever is using the PC
        string? copied = null; module.CopyInstead = text => { copied = text; return Task.FromResult(true); }; // nor their clipboard
        var tune = new FakePlayer(); module.CreatePlayers = () => new FakePlayers { All = { tune } }; // never the music of whoever is using the PC
        module.CreateMic = post => said = new RecordedMic(pcm, post);
        module.EngineCommand = () => new System.Diagnostics.ProcessStartInfo(exe, EngineProtocol.Command);
        var live = SettingsService.Instance;
        live.UpdateDictation(d => { d.Enabled = true; d.Shortcut = "F24"; d.Model = Model.Id; d.Words = ["Kavya"]; }); // --dictation-hear says what the model makes of the name
        live.DeveloperMode = true;
        var window = createPod();
        window.Show();
        module.Start();
        try
        {
            var session = module.Session ?? throw new Exception("Dictation: the mod is on");
            void Shot(string name)
            {
                window.UpdateLayout();
                var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.Width, 120, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                image.Render(window);
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                using var file = File.Create($"obj/dictation-{name}.png");
                png.Save(file);
            }
            // How evenly the card draws, for the live part below.
            var frames = new List<(DictationPhase Phase, double Ms)>(); TimeSpan lastFrame = default;
            System.Windows.Media.CompositionTarget.Rendering += (_, e) =>
            {
                var at = ((System.Windows.Media.RenderingEventArgs)e).RenderingTime;
                if (at == lastFrame) return;
                if (lastFrame != default) frames.Add((session.Phase, (at - lastFrame).TotalMilliseconds));
                lastFrame = at;
            };
            // A press that someone's own typing spoiled is done again. One that fails without that is a real failure.
            long typedAt = 0; int redone = 0; bool watching = true;
            new Thread(() => { while (watching) { if (AgyPet.Native.KeySender.AnyModifierDown()) typedAt = Environment.TickCount64; Thread.Sleep(3); } }) { IsBackground = true }.Start();
            bool Spoiled(int keep)
            {
                if (Environment.TickCount64 - typedAt > 1500 || redone++ > 20) return false;
                session.Stop(); Up(f24); Pump(1600); session.Stop();
                results.RemoveRange(keep, results.Count - keep);
                return true;
            }
            Down(f24); Pump(60); Up(f24); Pump(600);
            Check(results.Count == 0 && session.Phase == DictationPhase.Idle, "a stray tap does nothing");

            for (int i = 1; i <= 20; i++)
            {
                Down(f24); Pump(300);
                if (session.Phase != DictationPhase.Listening && Spoiled(i - 1)) { i--; continue; }
                Check(session.Phase == DictationPhase.Listening && !session.IsHandsFree, $"hold {i} listens ({session.Phase}, hands-free {session.IsHandsFree})");
                if (i == 1)
                {
                    Pump(500); Shot("hold");
                    window.OpenModuleDrawer(); Check(!window.IsModuleDrawerOpen, "the drawer can't cover the mouth");
                    window.TouchTopEdge(); Pump(50); Check(!window.IsAodShowing && Card(window).Opacity == 1, "nor can the always-on display");
                }
                Up(f24);
                Check(Until(() => results.Count == i, 5000), $"hold {i} gives text ({session.Phase})");
            }
            var holds = results.ToList(); results.Clear();
            for (int i = 1; i <= 20; i++)
            {
                Down(f24); Pump(50); Up(f24); Pump(80); Down(f24); Pump(50); Up(f24);
                if (!Until(() => session.IsHandsFree, 300) && Spoiled(i - 1)) { i--; continue; }
                Check(session.IsHandsFree, $"double-tap {i} goes hands-free");
                Pump(550);
                if (i == 1) Shot("handsfree");
                Down(f24); Pump(40); Up(f24);
                if (!Until(() => results.Count == i, 5000) && Spoiled(i - 1)) { i--; continue; }
                Check(results.Count == i, $"double-tap {i} gives text ({session.Phase})");
            }
            if (results.Concat(holds).Select(r => r.Text).Distinct().Count() != 1) throw new Exception("Dictation: the same words every time");
            var waits = results.Concat(holds.Skip(1)).Select(r => r.Waited.TotalSeconds).Order().ToList();
            Console.WriteLine($"20 holds and 20 double-taps{(redone > 0 ? $" ({redone} redone, someone was typing)" : "")}, all the same words: \"{results[0].Text}\". {pcm.Length / 16000.0:F1} s of speech ready after {waits[waits.Count / 2]:F2} s (slowest {waits[^1]:F2} s, first with loading {holds[0].Waited.TotalSeconds:F2} s)");

            Check(!Directory.Exists(Recordings.Folder), "none of that was kept");
            live.UpdateDictation(d => { d.KeepRecordings = true; d.CopyUnpasted = false; });
            outcome = AgyPet.Native.PasteResult.Nowhere;
            Down(f24); Pump(300); Up(f24);
            Check(Until(() => session.Phase == DictationPhase.NotPasted, 5000), "nowhere to paste offers a copy");
            var card = Card(window); var view = (AgyPet.Controls.DictationCardView)card.ActiveView;
            Check(view.Button.Visibility != System.Windows.Visibility.Visible, "the face lands before its button");
            Pump(1300); Shot("notpasted");
            Check(view.Button is { Visibility: System.Windows.Visibility.Visible, ToolTip: "Copy the text" } && !view.IsMoving, "then the button is there and the card is at rest");
            Check(view.Message?.Text == "Copy your text" && copied == null, "it says what to do, and left the clipboard alone");
            Check(card.Applied.HoldsPointerCriticalUi && Math.Abs(card.Width - AgyPet.Controls.DictationCardView.WidthOf(view.Message!)) < .01, "and the pod holds still for it, as wide as the words");
            module.OnCardClicked(); Pump(30); Check(session.Phase == DictationPhase.NotPasted, "only the button copies");
            Check(Until(() => Directory.Exists(Recordings.Folder) && Directory.GetFiles(Recordings.Folder, "*.txt").Length == 1, 2000), "with the switch on, it is kept");
            Check(ReadWav(Directory.GetFiles(Recordings.Folder, "*.wav")[0]).SequenceEqual(pcm) && session.Phase == DictationPhase.NotPasted, "sound and all, and switching it didn't disturb the card");
            live.DeveloperMode = false; Check(!Directory.Exists(Recordings.Folder), "leaving Developer mode deletes them");
            live.DeveloperMode = true; live.UpdateDictation(d => d.KeepRecordings = false); session = module.Session!; Pump(500);
            results.RemoveAt(20); outcome = AgyPet.Native.PasteResult.Pasted;

            // The same sentence under so much hiss that it is under twice the background.
            float[] Hiss(double volume) { var rng = new Random(1); return pcm.Select(s => (float)(s + (rng.NextDouble() * 2 - 1) * volume)).ToArray(); }
            float Times(float[] sound) { var v = new VoiceClarity(); v.Add(sound); return v.Times; }
            double hiss = .001; while (Times(Hiss(hiss)) > 1.8) hiss *= 1.03;
            said.Says = Hiss(hiss); int pasted = pastes;
            do { Down(f24); Pump(500); } while (session.Phase != DictationPhase.Listening && Spoiled(20));
            card = Card(window); view = (AgyPet.Controls.DictationCardView)card.ActiveView;
            Check(Until(() => session.IsFaint && (view = (AgyPet.Controls.DictationCardView)card.ActiveView).Face.Faint == 1, 1000), "the ear leans in while a faint voice talks"); Shot("faint");
            Check(Until(() => view.Message?.Text == "Speak up a little", 2500), "then it asks for more voice"); Pump(500); Shot("faint-asks");
            Check(Until(() => view.Message == null, 3000), "and the mouth comes back while they talk"); Up(f24);
            Check(Until(() => session.Phase is DictationPhase.NotPasted or DictationPhase.NoSound, 8000), "a faint dictation ends");
            Pump(1300); Shot("faint-held");
            Console.WriteLine($"Faint ({Times(said.Says):F1} times the background): {session.Phase}, \"{(results.Count > 20 ? results[20].Text : "")}\"");
            Check(pastes == pasted && session.Phase == DictationPhase.NotPasted && (string)view.Button.ToolTip == "Copy the text anyway" && copied == null, "its words are held back and offered");
            said.Says = pcm; results.RemoveAt(20); session.Cancel();

            // Only sent while pod is taking Esc, so it can't reach another app.
            do { Down(f24); Pump(300); } while (!session.IsBusy && Spoiled(20));
            Check(session.IsBusy, "listening before Esc"); Check(Until(() => tune.Now == MediaNow.Paused, 1000), "music is paused"); Down(esc); Up(esc); Pump(50);
            Check(session.Phase == DictationPhase.Cancelled, "Esc cancels"); Up(f24); Pump(1200);
            Check(results.Count == 20 && session.Phase == DictationPhase.Idle && copied == null, "and nothing arrives later");
            Check(tune.Now == MediaNow.Playing && tune.Pauses == tune.Plays, "and the music plays again");
            Console.WriteLine($"Music paused {tune.Pauses} times and came back {tune.Plays} times");
            Check(!view.IsMoving && card.Visibility != System.Windows.Visibility.Visible, "hidden, the card draws nothing");
            window.OpenModuleDrawer(); Pump(400); Check(window.IsModuleDrawerOpen, "the drawer opens again");
            Down(f24); Pump(500); Check(!window.IsModuleDrawerOpen && card.Opacity == 1 && session.Phase == DictationPhase.Listening, "starting to dictate closes the drawer");
            Down(esc); Up(esc); Up(f24); Pump(1300);
            watching = false;
            foreach (var phase in new[] { DictationPhase.Listening, DictationPhase.Working })
            {
                var ms = frames.Where(f => f.Phase == phase).Select(f => f.Ms).Order().ToList();
                Console.WriteLine($"{phase}: {ms.Count} frames, usually {ms[ms.Count / 2]:F1} ms apart, 95% within {ms[(int)(ms.Count * .95)]:F1} ms, longest {ms[^1]:F0} ms, over 34 ms: {ms.Count(m => m > 34)}");
            }

            // The real microphone, never printing what it hears.
            module.Stop();
            int heard = 0; float peak = 0;
            using (var mic = new AgyPet.Native.MicCapture(a => window.Dispatcher.BeginInvoke(a)))
            {
                DictationProblem problem = DictationProblem.None;
                var watch = new System.Diagnostics.Stopwatch(); double first = 0;
                mic.Heard += (_, s) => { if (heard == 0) first = watch.Elapsed.TotalMilliseconds; heard += s.Length; peak = Math.Max(peak, s.Max(Math.Abs)); };
                mic.Failed += (_, p) => problem = p;
                Pump(1500);
                Check(heard == 0, "a prepared microphone hears nothing");
                Console.WriteLine("Windows shows the microphone in use while only prepared: " + InUse());
                watch.Start(); int id = mic.Start(); Pump(1000);
                string during = InUse();
                bool stopped = false; mic.Stop(id, () => stopped = true); Check(Until(() => stopped, 1000), "stops");
                Check(problem == DictationProblem.None && heard is > 14000 and < 18000, $"a second of sound arrives ({heard} samples, {problem})");
                int before = heard; Pump(400); Check(heard == before, "and none after stopping");
                Console.WriteLine($"Microphone: first sound after {first:F0} ms, {heard / 16000.0:F2} s heard in 1 s, peak {peak:P1}. In use while recording: {during}, after: {InUse()}");
            }

            static string InUse()
            {
                // Started from a packaged app such as Claude, the test is filed under that app.
                using var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone");
                var names = new List<string>();
                foreach (var parent in new[] { root, root?.OpenSubKey("NonPackaged") })
                    foreach (string name in parent?.GetSubKeyNames() ?? [])
                    {
                        using var key = parent!.OpenSubKey(name);
                        if (key?.GetValue("LastUsedTimeStop") is long stop && stop == 0) names.Add(name.Split('#')[^1].Split('_')[0]);
                    }
                return names.Count == 0 ? "no" : "yes, by " + string.Join(" and ", names);
            }

            // Scroll Lock stands in for Caps Lock, which other dictation apps may be listening for.
            const int scrollLock = 0x91;
            bool on = AgyPet.Native.KeyHook.IsSwitchedOn(scrollLock);
            AgyPet.Native.KeySender.Tap(scrollLock); Pump(80); bool switched = AgyPet.Native.KeyHook.IsSwitchedOn(scrollLock) != on;
            AgyPet.Native.KeySender.Tap(scrollLock); Pump(80);
            Check(switched && AgyPet.Native.KeyHook.IsSwitchedOn(scrollLock) == on, "a lock key can be read, switched and put back");
            Console.WriteLine("Dictation live test passed.");
        }
        finally { Up(f24); module.Stop(); window.Close(); }
    }

    static AgyPet.Controls.PodCardHost Card(System.Windows.DependencyObject root)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is AgyPet.Controls.PodCardHost { Module: DictationModule } host) return host;
            if (child is not AgyPet.Controls.PodCardHost && Card(child) is { } found) return found;
        }
        return null!;
    }

    // Every state of both looks as one picture per scale. With the mockup's own pictures (mock-100.png...) it says how much differs.
    public static void Faces(string folder)
    {
        var poses = new List<(DictationPhase Phase, double T, double Level, double Faint)>
        {
            (DictationPhase.Listening, .8, 0, 0), (DictationPhase.Listening, .8, .3, 0), (DictationPhase.Listening, 1.02, .62, 0), (DictationPhase.Listening, 1.1, 1, 0),
            (DictationPhase.Working, .05, 0, 0), (DictationPhase.Working, .2, 0, 0), (DictationPhase.Working, .35, 0, 0), (DictationPhase.Working, .5, 0, 0),
            (DictationPhase.Done, .05, 0, 0), (DictationPhase.Done, .15, 0, 0), (DictationPhase.Done, .55, 0, 0), (DictationPhase.Done, 1.2, 0, 0),
            (DictationPhase.Cancelled, 0, 0, 0), (DictationPhase.Cancelled, .07, 0, 0), (DictationPhase.Cancelled, .2, 0, 0), (DictationPhase.Cancelled, .35, 0, 0),
            (DictationPhase.NoSound, .2, 0, 0), (DictationPhase.NoSound, .58, 0, 0), (DictationPhase.NoSound, .65, 0, 0), (DictationPhase.NoSound, 1, 0, 0),
            (DictationPhase.NotPasted, .2, 0, 0), (DictationPhase.NotPasted, .58, 0, 0), (DictationPhase.NotPasted, 1, 0, 0), (DictationPhase.Copied, .4, 0, 0),
            (DictationPhase.Listening, .8, .5, .2), (DictationPhase.Listening, .8, .5, .5), (DictationPhase.Listening, .8, .5, 1), (DictationPhase.Listening, .8, 0, 1),
            (DictationPhase.NotPasted, .2, 0, 1), (DictationPhase.NotPasted, .58, 0, 1), (DictationPhase.NotPasted, .65, 0, 1), (DictationPhase.NotPasted, 1, 0, 1),
        };
        foreach (double scale in new[] { 1, 1.5, 2 })
        {
            var visual = new System.Windows.Media.DrawingVisual();
            using (var c = visual.RenderOpen())
            {
                c.DrawRectangle(System.Windows.Media.Brushes.White, null, new System.Windows.Rect(0, 0, 440, 800));
                for (int i = 0; i < poses.Count * 2; i++)
                {
                    var (phase, t, level, faint) = poses[i % poses.Count];
                    c.PushTransform(new System.Windows.Media.TranslateTransform(55 + i % 4 * 110, 25 + i / 4 * 50));
                    c.DrawRoundedRectangle(System.Windows.Media.Brushes.Black, null, new System.Windows.Rect(-53, -23, 106, 46), 23, 23);
                    c.DrawRoundedRectangle(new System.Windows.Media.SolidColorBrush(AgyPet.Controls.PodPalette.Pink), null, new System.Windows.Rect(-50, -20, 100, 40), 20, 20);
                    AgyPet.Controls.DictationFaces.Draw(c, i < poses.Count ? DictationLook.BigMouth : DictationLook.Lines,
                        new(phase, t, phase == DictationPhase.Working ? t + .1 : 5.02, _ => level, Faint: faint), still: false);
                    c.Pop();
                }
            }
            var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(440 * scale), (int)(800 * scale), 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
            picture.Render(visual);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
            using (var file = File.Create(Path.Combine(folder, $"pod-{scale * 100}.png"))) png.Save(file);

            string mock = Path.Combine(folder, $"mock-{scale * 100}.png");
            if (!File.Exists(mock)) continue;
            var other = new System.Windows.Media.Imaging.FormatConvertedBitmap(new System.Windows.Media.Imaging.BitmapImage(new Uri(Path.GetFullPath(mock))), System.Windows.Media.PixelFormats.Pbgra32, null, 0);
            int w = picture.PixelWidth, h = picture.PixelHeight;
            byte[] a = new byte[w * h * 4], b = new byte[w * h * 4];
            picture.CopyPixels(a, w * 4, 0); other.CopyPixels(new System.Windows.Int32Rect(0, 0, w, h), b, w * 4, 0);
            var worst = Enumerable.Range(0, poses.Count * 2).Select(i =>
            {
                int x0 = (int)(i % 4 * 110 * scale), y0 = (int)(i / 4 * 50 * scale), off = 0;
                for (int y = 0; y < (int)(50 * scale); y++) for (int x = 0; x < (int)(110 * scale); x++)
                    { int p = ((y0 + y) * w + x0 + x) * 4; if (Math.Abs(a[p] - b[p]) + Math.Abs(a[p + 1] - b[p + 1]) + Math.Abs(a[p + 2] - b[p + 2]) > 240) off++; }
                return (Name: $"{(i < poses.Count ? "mouth" : "lines")} {poses[i % poses.Count].Phase} {(poses[i % poses.Count].Faint > 0 ? "faint " : "")}{poses[i % poses.Count].T}", Off: off * 100.0 / (5500 * scale * scale));
            }).OrderByDescending(x => x.Off).ToList();
            Console.WriteLine($"{scale * 100}%: clearly different pixels per card, average {worst.Average(x => x.Off):F2}%, most: {string.Join(", ", worst.Take(4).Select(x => $"{x.Name} {x.Off:F1}%"))}");
        }
    }

    sealed class FakePlayer : IMediaPlayer
    {
        public MediaNow Now { get; private set; } = MediaNow.Playing;
        public int Pauses, Plays, Listeners; public bool Refuses, Broken; public Task Slow = Task.CompletedTask;
        private Action? _changed;
        public event Action? Changed { add { _changed += value; Listeners++; } remove { _changed -= value; Listeners--; } }
        public void Set(MediaNow now) { Now = now; _changed?.Invoke(); }
        public Task<bool> PauseAsync()
        {
            if (Broken) throw new InvalidOperationException("closed");
            if (Refuses) return Task.FromResult(false);
            Pauses++; _ = Slow.ContinueWith(_ => Set(MediaNow.Paused), TaskContinuationOptions.ExecuteSynchronously); return Task.FromResult(true);
        }
        public Task<bool> PlayAsync() { if (Broken) throw new InvalidOperationException("closed"); Plays++; Set(MediaNow.Playing); return Task.FromResult(true); }
        public void Dispose() { }
    }
    sealed class FakePlayers : IMediaPlayers
    {
        public List<FakePlayer> All = new(); public Task Ready = Task.CompletedTask;
        public async Task<IReadOnlyList<IMediaPlayer>> PlayingAsync() { await Ready; return All.Where(p => p.Now == MediaNow.Playing).ToList(); }
    }

    static async Task Music()
    {
        FakePlayers players = null!; FakePlayer a = null!, b = null!; MediaPauser pauser = null!;
        void New() { players = new() { All = { (a = new()), (b = new()) } }; pauser = new(players) { SlowPause = Ms(500) }; }
        async Task Quiet(bool on) { pauser.SetQuiet(on); await pauser.Settled; }

        New(); b.Set(MediaNow.Paused); await Quiet(true);
        Check(a.Now == MediaNow.Paused && b.Pauses == 0, "what plays is paused"); await Quiet(false);
        Check(a is { Now: MediaNow.Playing, Plays: 1, Listeners: 0 } && b is { Now: MediaNow.Paused, Plays: 0 }, "and plays again, but not what you had paused yourself");
        New(); await Quiet(true); await Quiet(false); Check(a.Plays == 1 && b.Plays == 1, "several at once"); await Quiet(false); Check(a.Plays == 1, "only once");
        New(); await Quiet(true); a.Set(MediaNow.Playing); a.Set(MediaNow.Paused); b.Set(MediaNow.Playing); await Quiet(false);
        Check(a is { Plays: 0, Now: MediaNow.Paused } && b.Plays == 0, "press play or pause meanwhile and it is yours again");
        New(); await Quiet(true); a.Set(MediaNow.Other); b.Broken = true; await Quiet(false); Check(a.Plays == 0 && b.Listeners == 0, "a closed app is left alone");
        New(); a.Refuses = true; b.Broken = true; await Quiet(true); await Quiet(false); Check(a is { Plays: 0, Listeners: 0 } && b.Listeners == 0, "so is one that won't pause");
        New(); var slow = new TaskCompletionSource(); a.Slow = slow.Task; await Quiet(true); pauser.SetQuiet(false); await Task.Delay(50);
        Check(a.Plays == 0, "a slow app is waited for"); slow.SetResult(); await pauser.Settled; Check(a is { Plays: 1, Now: MediaNow.Playing }, "so it doesn't stay paused");
        New(); pauser = new(players); slow = new(); a.Slow = slow.Task; await Quiet(true); pauser.SetQuiet(false); await Task.Delay(50); var next = System.Diagnostics.Stopwatch.StartNew(); await Quiet(true);
        Check(next.ElapsedMilliseconds < 1000 && a.Plays == 0, "dictating again ends that wait"); slow.SetResult(); await Quiet(false);
        Check(a.Now == MediaNow.Playing && b.Now == MediaNow.Playing && a.Listeners == 0, "and the slow one still comes back");
        New(); var ready = new TaskCompletionSource(); players.Ready = ready.Task; pauser.SetQuiet(true); pauser.SetQuiet(false); pauser.SetQuiet(true); ready.SetResult(); await pauser.Settled;
        Check(a is { Now: MediaNow.Paused, Pauses: 1, Plays: 0 }, "dictating again at once doesn't play in between"); await Quiet(false); Check(a.Now == MediaNow.Playing, "and it still comes back");
        New(); await Quiet(true); a.Set(MediaNow.Playing); await Quiet(false); await Quiet(true); await Quiet(false); Check(a is { Pauses: 2, Plays: 1 }, "the next dictation pauses it again");
        Check(new DictationSettings().PauseMusic, "on unless you switch it off");
    }

    // With real players that this test starts itself, never yours: a Windows media player, and a browser tab. --ui-media <folder for the browser's files>
    public static void RealPlayers(string folder)
    {
        Directory.CreateDirectory(folder);
        string wav = Path.Combine(folder, "tone.wav");
        using (var w = new BinaryWriter(File.Create(wav)))
        {
            const int rate = 16000, seconds = 60; int bytes = rate * seconds * 2;
            w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(bytes);
            for (int i = 0; i < rate * seconds; i++) w.Write((short)(12 * Math.Sin(i * .1))); // about -69 dB: there, but nobody hears it
        }
        var before = Ids(); Console.WriteLine($"Players already there, left alone: {before.Count}");
        using var player = new Windows.Media.Playback.MediaPlayer { Source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(wav)) };
        player.Play();
        string page = Path.Combine(folder, "tab.html"); File.WriteAllText(page, "<title>pod test</title><audio src=tone.wav autoplay loop controls></audio>");
        string edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
        var tab = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(edge) { UseShellExecute = false, ArgumentList = { $"--user-data-dir={Path.Combine(folder, "profile")}", "--no-first-run", "--no-default-browser-check", "--autoplay-policy=no-user-gesture-required", "--headless=new", new Uri(page).ToString() } })!;
        try
        {
            Check(Wait(() => Mine().Count(p => p.State == "Playing") == 2, 15000), $"both players are playing ({string.Join(", ", Mine())})");
            var pauser = new MediaPauser(new AgyPet.Native.WindowsMediaPlayers { Mine = id => !before.Contains(id) });
            foreach (int hold in new[] { 1000, 1000, 1000, 60, 0 })
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); pauser.SetQuiet(true); bool paused = hold == 0 || Wait(() => Mine().All(p => p.State == "Paused"), hold); double after = clock.Elapsed.TotalMilliseconds;
                if (hold >= 1000) Check(paused, $"both pause ({string.Join(", ", Mine())})");
                clock.Restart(); pauser.SetQuiet(false); Check(pauser.Settled.Wait(6000) && Wait(() => Mine().Count(p => p.State == "Playing") == 2, 3000), $"both play again ({string.Join(", ", Mine())})");
                Console.WriteLine(hold >= 1000 ? $"Both paused after {after:F0} ms, playing again after {clock.Elapsed.TotalMilliseconds:F0} ms" : $"Let go after {hold} ms: still playing in the end");
            }
            player.Pause(); Check(Wait(() => Mine().Count(p => p.State == "Paused") == 1, 3000), "one is paused by hand");
            Console.WriteLine($"by hand:   {string.Join(", ", Mine())}"); pauser.SetQuiet(true); pauser.Settled.Wait(6000); Thread.Sleep(300);
            Console.WriteLine($"dictating: {string.Join(", ", Mine())}"); pauser.SetQuiet(false); pauser.Settled.Wait(6000); Wait(() => Mine().Any(p => p.State == "Playing"), 5000); Thread.Sleep(300);
            Console.WriteLine($"after:     {string.Join(", ", Mine())}, player itself {player.PlaybackSession.PlaybackState}");
            Check(Mine().Count(p => p.State == "Playing") == 1 && player.PlaybackSession.PlaybackState == Windows.Media.Playback.MediaPlaybackState.Paused, "and it stays paused");
            Check(before.SetEquals(Ids().Intersect(before)), "nothing else was touched");
            Console.WriteLine("Real players: paused, played again, and what was paused by hand stayed paused.");
        }
        finally { tab.Kill(entireProcessTree: true); tab.WaitForExit(3000); }

        List<(string Id, string State)> Sessions() => Task.Run(async () => (await Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync()).GetSessions().Select(s => (s.SourceAppUserModelId, s.GetPlaybackInfo().PlaybackStatus.ToString())).ToList()).Result;
        HashSet<string> Ids() => Sessions().Select(s => s.Id).ToHashSet();
        List<(string Id, string State)> Mine() => Sessions().Where(s => !before.Contains(s.Id)).ToList();
        static bool Wait(Func<bool> done, double ms) { var c = System.Diagnostics.Stopwatch.StartNew(); while (!done()) { if (c.Elapsed.TotalMilliseconds > ms) return false; Thread.Sleep(20); } return true; }
    }

    static void RecordingsTests()
    {
        Check(Recordings.Folder.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase), "tests stay out of the real folder");
        Check(!new DictationSettings().KeepRecordings, "nothing is kept unless you ask");
        string[] Files(string kind) => Directory.Exists(Recordings.Folder) ? Directory.GetFiles(Recordings.Folder, kind).Order(StringComparer.Ordinal).ToArray() : [];
        var sound = Enumerable.Range(0, 1600).Select(i => (float)Math.Sin(i * .1) * .3f).ToArray();
        DictationResult Result(int i) => new($"Text {i}.", Ms(100), Ms(300), false, 9, sound, ["Text", $"{i}."]);

        Recordings.SetOn(false); Recordings.Save(Result(0), "Nano", true, DateTime.Now);
        Check(Files("*").Length == 0, "switched off, nothing is written");
        Recordings.SetOn(true);
        Recordings.Save(Result(0) with { Sound = null }, "Nano", true, DateTime.Now);
        Check(Files("*").Length == 0, "no sound, no file");
        for (int i = 1; i <= 7; i++) Recordings.Save(Result(i), "Nano", i != 7, new DateTime(2026, 1, 1, 0, 0, i));
        Check(Files("*.wav").Length == Recordings.Most && Files("*.txt").Length == Recordings.Most, "only the last few stay");
        Check(File.ReadAllText(Files("*.txt")[0]).StartsWith("Text 3.") && File.ReadAllText(Files("*.txt")[^1]) is var last && last.StartsWith("Text 7.") && last.Contains("Pasted: no") && last.Contains("Part 2: 7."), "with their text and parts");
        Check(ReadWav(Files("*.wav")[0]).SequenceEqual(sound), "the sound is exactly what the model got");
        string mine = Path.Combine(Recordings.Folder, "notes.md"); File.WriteAllText(mine, "mine");
        Recordings.SetOn(false);
        Check(Files("*").SequenceEqual([mine]), "switching off deletes them, and nothing else");
        File.Delete(mine); Recordings.SetOn(false);
        Check(!Directory.Exists(Recordings.Folder), "and the empty folder");

        var mic = new FakeMic(); var engine = new FakeEngine(); TimeSpan now = Ms(1000); var got = new List<DictationResult>();
        var s = new DictationSession(mic, engine, () => now) { Deliver = r => { got.Add(r); return Task.FromResult(DictationOutcome.Pasted); } };
        foreach (bool keep in new[] { false, true })
        {
            s.KeepSound = keep;
            s.Press(now); now += Ms(200); s.Tick(now); mic.Say(Sound(1, .3)); now += Ms(800); s.Release(now); now += DictationSession.LongestTail; s.Tick(now);
            engine.Asked[^1].Answer.SetResult("Hello.");
            Check(got[^1].Text == "Hello." && (keep ? got[^1] is { Sound.Length: 16000, Parts: ["Hello."] } : got[^1] is { Sound: null, Parts: null }), $"the session hands over the sound only when asked ({keep})");
            now += Ms(5000); s.Tick(now);
        }
    }

    // How much of the last word is lost when you let go while saying it, on a real recording: --dictation-tail <wav>
    public static void TailLoss(string wav)
    {
        const int late = 1600, step = 160; // sound reaches pod 0.1 s after it was made
        float[] pcm = ReadWav(wav);
        var levels = new SpeechGate(); var ends = new List<int>(); bool spoke = false;
        for (int at = 0; at + step <= pcm.Length; at += step)
        {
            levels.Add(pcm.AsSpan(at, step));
            if (at < 48000) continue;
            double? quiet = levels.QuietSeconds();
            if (quiet < .03) spoke = true;
            if (spoke && quiet >= .3) { ends.Add(at + step - (int)(quiet.Value * 16000)); spoke = false; } // a word, then a pause
        }
        foreach (int early in new[] { 0, 100, 200, 300 })
        {
            double before = 0, after = 0, waited = 0; int cutBefore = 0, cutAfter = 0;
            foreach (int end in ends)
            {
                int release = end - early * 16, sent = 0; TimeSpan now = default; double T(int sample) => sample / 16.0;
                var mic = new FakeMic(); var s = new DictationSession(mic, new FakeEngine(), () => now);
                s.Press(now); now = Ms(200); s.Tick(now); int t = 3200;
                for (; mic.Stops == 0; t += step)
                {
                    now = Ms(T(t));
                    if (t - late - sent >= 800) { mic.Say(pcm[sent..Math.Min(pcm.Length, sent + 800)]); sent += 800; }
                    if (t >= release && s.Phase == DictationPhase.Listening) s.Release(now);
                    s.Tick(now);
                }
                double lostBefore = Math.Max(0, T(end - (release + 2400 - late))), lost = Math.Max(0, T(end - (t - step - late)));
                before += lostBefore; after += lost; waited += T(t - step - release); if (lostBefore > 30) cutBefore++; if (lost > 30) cutAfter++;
            }
            Console.WriteLine($"let go {early} ms before the word ends: cut off {cutBefore} of {ends.Count} before (avg {before / ends.Count:F0} ms lost), {cutAfter} now (avg {after / ends.Count:F0} ms), listening {waited / ends.Count:F0} ms after letting go instead of 150");
        }
    }

    // How the mouth moves to a recording, as numbers and a strip of moments: --dictation-voice <wav> <picture.png>
    public static void Voice(string wav, string png)
    {
        float[] pcm = ReadWav(wav);
        var gate = new SpeechGate(); var meter = new VoiceMeter(); var levels = new List<double>();
        var voice = new VoiceClarity(); var ear = new List<string>(); bool shown = false;
        for (int at = 0; at < pcm.Length; at += 800)
        {
            voice.Add(pcm.AsSpan(at, Math.Min(800, pcm.Length - at)));
            if (voice.IsFaint != shown) ear.Add($"{((shown = voice.IsFaint) ? "leans in" : "leaves")} at {at / 16000.0:F1} s");
        }
        Console.WriteLine($"{Path.GetFileName(wav)}: voice {voice.Times:F1} times the background, {(voice.WasTooFaint ? "HELD BACK" : "pasted")}; ear: {(ear.Count == 0 ? "never" : string.Join(", ", ear))}");
        const int packet = 160; int sent = 0; // 10 ms, as the microphone sends it
        for (int frame = 0; frame * 16000 / 60 < pcm.Length; frame++)
        {
            for (; sent + packet <= frame * 16000 / 60; sent += packet) gate.Add(pcm.AsSpan(sent, packet));
            meter.Update(gate.Level, 1 + frame / 60.0);
            levels.Add(meter.Level);
        }
        string Share(IEnumerable<double> l) { var all = l.ToList(); return $"wide open {all.Count(v => v > .6) * 100 / all.Count}%, half {all.Count(v => v is > .25 and <= .6) * 100 / all.Count}%, nearly shut {all.Count(v => v <= .25) * 100 / all.Count}%"; }
        Console.WriteLine($"{Path.GetFileName(wav)}: {Share(levels)}; first 3 s: {Share(levels.Take(180))}; goes from under .25 to over .5 {levels.Aggregate((N: 0, Open: true), (s, v) => v < .25 ? (s.N, false) : v > .5 && !s.Open ? (s.N + 1, true) : s).N} times in {levels.Count / 60} s");
        var visual = new System.Windows.Media.DrawingVisual();
        using (var c = visual.RenderOpen())
            for (int i = 0; i < 40; i++)
            {
                double level = levels[Math.Min(levels.Count - 1, i * 6)]; // every 0.1 s
                c.PushTransform(new System.Windows.Media.TranslateTransform(55 + i % 8 * 110, 25 + i / 8 * 50));
                c.DrawRoundedRectangle(new System.Windows.Media.SolidColorBrush(AgyPet.Controls.PodPalette.Pink), new(System.Windows.Media.Brushes.Black, 3), new System.Windows.Rect(-51.5, -21.5, 103, 43), 21.5, 21.5);
                AgyPet.Controls.DictationFaces.Draw(c, DictationLook.BigMouth, new(DictationPhase.Listening, i * .1, i * .1, _ => level), still: false);
                c.Pop();
            }
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(880, 250, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); picture.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
        using var file = File.Create(png); encoder.Save(file);
    }

    static void Meter()
    {
        static double Say(VoiceMeter m, double loud, ref double now, double seconds) { for (double end = now + seconds; now < end; now += 1 / 60.0) m.Update(loud, now); return m.Level; }
        foreach (var (quiet, voice, name) in new[] { (.0046, .02, "a quiet, noisy microphone"), (.0005, .1, "a good microphone") })
        {
            var m = new VoiceMeter(); double now = 5;
            Say(m, quiet, ref now, 1); Say(m, voice, ref now, 1);
            Check(m.Level > .6, $"{name} opens the mouth ({m.Level:F2})");
            Check(Say(m, quiet, ref now, .5) < .1, $"{name}: silence closes it ({m.Level:F2})");
            Say(m, voice, ref now, .3); now += 5; m.Update(voice, now); m.Update(voice, now);
            Check(m.Level < .5 && m.Ago(1) == 0, "a new dictation starts closed");
            Check(Say(m, voice, ref now, .3) > .6, $"{name} is remembered next time ({m.Level:F2})");
        }
        var none = new VoiceMeter(); double t = 1; Check(Say(none, 0, ref t, 1) == 0, "no sound yet keeps it closed");
    }

    // The live tests take the model from POD_MODEL: cohere (the default) or parakeet.
    static SpeechModel Model => ModelStore.Get(Environment.GetEnvironmentVariable("POD_MODEL"));

    static void SettingsTests()
    {
        var s = new DictationSettings();
        Check(!s.Enabled && s.Shortcut == "CapsLock" && s.DoubleTap && s.HandsFreeShortcut == "", "off by default, on Caps Lock");
        s.Shortcut = "A"; s.HandsFreeShortcut = "Ctrl+C"; s.Normalize();
        Check(s.Shortcut == "CapsLock" && s.HandsFreeShortcut == "", "a hand-edited bad shortcut goes back to the default");
        Check(s.Model == "cohere", "Cohere is the default");
        s.Model = "parakeet"; s.Normalize(); Check(s.Model == "parakeet", "the model choice is kept");
        var old = System.Text.Json.JsonSerializer.Deserialize<DictationSettings>("""{"Model":"parakeet"}""")!;
        var saved = System.Text.Json.JsonSerializer.Deserialize<DictationSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
        Check(old.Model == "cohere" && saved.Model == "parakeet", "an old saved default moves to Cohere, a choice made since stays");
        s.Model = "nonsense"; s.Normalize(); Check(s.Model == "cohere", "an unknown model goes back to the default");
        s.HandsFreeShortcut = "CapsLock"; s.Normalize(); Check(s.HandsFreeShortcut == "", "one shortcut can't do both jobs");

        var live = SettingsService.Instance;
        bool dev = live.DeveloperMode;
        live.DictationEnabled = true;
        live.DeveloperMode = false; Check(new DictationModule().IsEnabled, "on without Developer mode");
        live.DictationEnabled = false; live.DeveloperMode = dev;
    }
}
