using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.Pomodoro;
using AgyPet.Notifications;

static partial class PomodoroTests
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Pomodoro: " + message); }

    static readonly DateTimeOffset T0 = new(2026, 10, 14, 9, 0, 0, TimeSpan.Zero);
    static readonly PomodoroOptions Default = new(AutoStartFocusAfterBreak: false, BreakAfterLastFocus: false);

    public static void Run()
    {
        EngineTests();
        SettingsTests();
        StoreTests();
        LookTests();
        ModuleTests();
        MomentTests();
        Console.WriteLine("Pomodoro engine (start, pause, transitions, catch-up, display), settings steps, state store and module (presentation, locking, toasts, persistence, stop, disable), digit weights, round lines and changeovers tests passed.");
    }

    static TimeSpan Min(double m) => TimeSpan.FromMinutes(m);
    static TimeSpan Sec(double s) => TimeSpan.FromSeconds(s);

    static void EngineTests()
    {
        var s = PomodoroEngine.Start(25, 5, 3, T0);
        Check(s is { Phase: PomodoroPhase.Focus, Cycle: 1, Running: true } && s.EndsUtc == T0 + Min(25), "start begins focus 1");
        Check(PomodoroEngine.Format(PomodoroEngine.RemainingAt(s, T0)) == "25:00", "shows the full focus at the start");
        Check(PomodoroEngine.Format(PomodoroEngine.RemainingAt(s, T0 + Sec(0.4))) == "25:00", "rounds up within a second");
        Check(PomodoroEngine.Format(PomodoroEngine.RemainingAt(s, T0 + Min(25) - Sec(0.5))) == "00:01", "never shows 00:00 while running");
        Check(PomodoroEngine.NextTick(s, T0) == T0 + Sec(1), "next tick one second in");
        Check(PomodoroEngine.NextTick(s, T0 + Sec(0.3)) == T0 + Sec(1), "tick aligned to the period, not the clock");
        Check(Math.Abs(PomodoroEngine.FractionRemaining(s, T0) - 1) < 1e-9, "full fill at the start");
        Check(Math.Abs(PomodoroEngine.FractionRemaining(s, T0 + Min(12.5)) - 0.5) < 1e-9, "half fill halfway");
        // The sketch: 16:12 left of 25:00 ≈ 65% fill.
        Check(Math.Abs(PomodoroEngine.FractionRemaining(s, T0 + Min(25) - Sec(16 * 60 + 12)) - 0.648) < 1e-3, "16:12 left is 64.8%");

        var paused = PomodoroEngine.Pause(s, T0 + Sec(100));
        Check(!paused.Running && paused.Remaining == Sec(1400) && PomodoroEngine.NextTick(paused, T0 + Sec(200)) == null, "pause freezes the remaining time");
        Check(PomodoroEngine.RemainingAt(paused, T0 + Min(60)) == Sec(1400), "paused time doesn't move");
        var resumed = PomodoroEngine.Resume(paused, T0 + Sec(500));
        Check(resumed.Running && resumed.EndsUtc == T0 + Sec(1900), "resume continues from where it paused");
        Check(PomodoroEngine.TogglePlay(s, T0 + Sec(1), 25, 5, 3).Running == false, "play button pauses a running period");

        // Focus → break automatically; break boundary measured from the focus end, not from now.
        var afterFocus = PomodoroEngine.Advance(s, T0 + Min(25) + Sec(3), Default);
        Check(afterFocus.State is { Phase: PomodoroPhase.Break, Cycle: 1, Running: true } && afterFocus.State.EndsUtc == T0 + Min(30), "break starts at the focus end");
        Check(afterFocus.Transitions.SequenceEqual(new[] { PomodoroTransition.BreakStarted }), "break transition reported");
        Check(PomodoroEngine.FractionRemaining(afterFocus.State, T0 + Min(27.5)) == 0.5, "break fill drains over the break");

        // Default: after a break, wait for Play.
        var afterBreak = PomodoroEngine.Advance(afterFocus.State, T0 + Min(30), Default);
        Check(afterBreak.State is { Phase: PomodoroPhase.AwaitingFocus, Cycle: 2, Running: false } && afterBreak.State.Remaining == Min(25), "waits for the next focus");
        Check(afterBreak.Transitions.SequenceEqual(new[] { PomodoroTransition.AwaitingFocus }), "waiting reported");
        Check(PomodoroEngine.FractionRemaining(afterBreak.State, T0 + Min(40)) == 0, "no fill while waiting");
        var focus2 = PomodoroEngine.TogglePlay(afterBreak.State, T0 + Min(40), 25, 5, 3);
        Check(focus2 is { Phase: PomodoroPhase.Focus, Cycle: 2, Running: true } && focus2.EndsUtc == T0 + Min(65), "play starts the waiting focus");

        // Setting: auto-start the next focus after a break.
        var auto = PomodoroEngine.Advance(afterFocus.State, T0 + Min(30), Default with { AutoStartFocusAfterBreak = true });
        Check(auto.State is { Phase: PomodoroPhase.Focus, Cycle: 2, Running: true } && auto.State.EndsUtc == T0 + Min(55), "auto-start begins focus 2");
        Check(auto.Transitions.SequenceEqual(new[] { PomodoroTransition.FocusStarted }), "auto focus reported");

        // Last focus: by default the session ends; the setting adds a final break.
        var single = PomodoroEngine.Start(25, 5, 1, T0);
        var done = PomodoroEngine.Advance(single, T0 + Min(25), Default);
        Check(done.State.Phase == PomodoroPhase.Idle && done.Transitions.SequenceEqual(new[] { PomodoroTransition.SessionComplete }), "no break after the last focus by default");
        var lastBreak = PomodoroEngine.Advance(single, T0 + Min(25), Default with { BreakAfterLastFocus = true });
        Check(lastBreak.State.Phase == PomodoroPhase.Break, "break after the last focus when enabled");
        var lastDone = PomodoroEngine.Advance(lastBreak.State, T0 + Min(30), Default with { BreakAfterLastFocus = true });
        Check(lastDone.State.Phase == PomodoroPhase.Idle && lastDone.Transitions.Last() == PomodoroTransition.SessionComplete, "session ends after that break");

        // Catch-up across many boundaries (sleep / app closed).
        var sleptDefault = PomodoroEngine.Advance(s, T0 + Min(180), Default);
        Check(sleptDefault.State is { Phase: PomodoroPhase.AwaitingFocus, Cycle: 2 } && sleptDefault.Transitions.Count == 2, "catch-up stops where Play is needed");
        var sleptAuto = PomodoroEngine.Advance(s, T0 + Min(180), Default with { AutoStartFocusAfterBreak = true });
        Check(sleptAuto.State.Phase == PomodoroPhase.Idle
            && sleptAuto.Transitions.SequenceEqual(new[] { PomodoroTransition.BreakStarted, PomodoroTransition.FocusStarted, PomodoroTransition.BreakStarted,
                PomodoroTransition.FocusStarted, PomodoroTransition.SessionComplete }), "catch-up can finish a whole auto-run session");
        Check(PomodoroEngine.Advance(paused, T0 + Min(180), Default).Transitions.Count == 0, "paused sessions don't advance");
        Check(PomodoroEngine.Advance(s, T0 + Min(10), Default).State == s, "nothing changes mid-period");
    }

    static void SettingsTests()
    {
        Check(PomodoroSettings.StepFocus(25, 1) == 30 && PomodoroSettings.StepFocus(25, -1) == 20, "focus moves in 5-minute steps");
        Check(PomodoroSettings.StepFocus(10, -1) == 9 && PomodoroSettings.StepFocus(9, 1) == 10 && PomodoroSettings.StepFocus(10, 1) == 15, "1-minute steps below 10");
        Check(PomodoroSettings.StepFocus(5, -1) == 5 && PomodoroSettings.StepFocus(90, 1) == 90, "focus range 5–90");
        Check(PomodoroSettings.StepBreak(1, -1) == 1 && PomodoroSettings.StepBreak(30, 1) == 30 && PomodoroSettings.StepBreak(5, 1) == 6, "break range 1–30");
        Check(PomodoroSettings.StepRepeat(1, -1) == 1 && PomodoroSettings.StepRepeat(8, 1) == 8, "repeat range 1–8");
        var d = new PomodoroSettings();
        Check(d is { FocusMinutes: 25, BreakMinutes: 5, Repeat: 3, AutoStartFocusAfterBreak: false, BreakAfterLastFocus: false, NotificationsEnabled: false, Enabled: false }, "defaults");
        var odd = new PomodoroSettings { FocusMinutes = 500, BreakMinutes = 0, Repeat = 40 };
        odd.Normalize();
        Check(odd is { FocusMinutes: 90, BreakMinutes: 1, Repeat: 8 }, "edited config values are clamped");
    }

    static void StoreTests()
    {
        string path = Path.Combine(Path.GetTempPath(), $"agpod-pomodoro-{Guid.NewGuid():N}.json");
        try
        {
            var store = new PomodoroStateStore(path);
            Check(store.Load() == PomodoroState.Idle, "missing file is idle");
            var s = PomodoroEngine.Start(25, 5, 3, T0);
            store.Save(s);
            Check(store.Load() == s, "state round-trips");
            File.WriteAllText(path, "{ not json");
            Check(store.Load() == PomodoroState.Idle, "corrupt file is idle");
            File.WriteAllText(path, """{"Phase":1,"Cycle":9,"Running":true,"EndsUtc":null,"Remaining":"00:00:00","FocusMinutes":25,"BreakMinutes":5,"Repeat":3}""");
            Check(store.Load() == PomodoroState.Idle, "invalid state is idle");
            store.Delete();
            Check(!File.Exists(path), "delete");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    sealed record Toast(string Key, string Title, string Body, IReadOnlyList<ToastNotificationService.ToastAction> Actions);

    static void ModuleTests()
    {
        string path = Path.Combine(Path.GetTempPath(), $"agpod-pomodoro-module-{Guid.NewGuid():N}.json");
        var now = T0;
        var toasts = new List<Toast>();
        var removed = new List<string>();
        var services = new PomodoroServices
        {
            Now = () => now,
            StatePath = path,
            ShowToast = (k, t, b, a, _) => toasts.Add(new Toast(k, t, b, a)),
            RemoveToast = k => removed.Add(k),
            UseToastRouting = false
        };
        var settings = SettingsService.Instance;
        settings.UpdatePomodoro(p => { p.Enabled = true; p.FocusMinutes = 25; p.BreakMinutes = 5; p.Repeat = 2; p.AutoStartFocusAfterBreak = false; p.BreakAfterLastFocus = false; });
        var module = new PomodoroModule(services);
        try
        {
            module.Start();
            Check(module.Presentation.Visibility == CardVisibility.Hidden, "idle Pomodoro has no pod card");
            Check(module.NormalSize == NormalPodSize.Small && module.LauncherColor == PomodoroModule.FocusColor && ((AgyPet.Modules.IPodModuleAccess)module).DrawerCard?.CardColor == PomodoroModule.Surface, "S width, orange circle and white card");
            Check(PomodoroModule.FocusColor == PodVisualSpec.PodOrange, "Focus color is PodOrange");
            Check(PomodoroModule.BreakColor == PodVisualSpec.Malachite, "Break color is Malachite");
            Check(module.LauncherIcon == MaterialSymbols.Nutrition, "Launcher icon is Nutrition");

            // Focus mini tests
            var mini = module.Mini;
            Check(mini.MiniId == "pomodoro.focus", "Mini ID is pomodoro.focus");
            Check(mini.MiniName == "Start focus", "Mini Name is Start focus");
            Check(!mini.IsExpandable, "Focus mini not expandable");
            Check(!mini.DefaultEnabled, "Focus mini off by default");

            settings.UpdatePomodoro(p => p.FocusMinutes = 40);
            Check(mini.MiniPresentation.Visible, "Mini visible while idle");
            Check(mini.MiniPresentation.Text == "Focus 40min", "Mini text is Focus 40min");
            Check(mini.MiniPresentation.Surface == PodVisualSpec.PodOrange, "Mini surface is PodOrange");
            Check(mini.MiniPresentation.Icon == MaterialSymbols.Nutrition, "Mini icon is Nutrition");

            mini.OnMiniClicked();
            Check(module.IsSessionActive && module.State.FocusMinutes == 40, "Mini click starts 40min session");
            Check(!mini.MiniPresentation.Visible, "Mini hidden while session active");

            module.StopSession();
            Check(!module.IsSessionActive, "Session stopped");
            Check(mini.MiniPresentation.Visible, "Mini visible again after StopSession");

            settings.UpdatePomodoro(p => p.FocusMinutes = 25);
            Check(mini.MiniPresentation.Text == "Focus 25min", "Mini text updated back to 25min");

            module.ShowDemo(PomodoroDemoKind.MiniFocus);
            Check(mini.MiniPresentation.Visible, "MiniFocus demo shows mini");
            Check(module.Presentation.Visibility == CardVisibility.Hidden, "MiniFocus demo hides card");
            module.StopDemo();
            var idle = module.BuildViewModel(expanded: false);
            Check(idle is { Time: "25:00", FillFraction: 0, Running: false, Repeat: 2, CurrentCycle: 1, Locked: false, ShowStop: false }, "idle view shows the focus length");

            Check(module.Step(PomodoroField.Focus, 1) && settings.Pomodoro.FocusMinutes == 30, "steppers change the defaults when idle");
            Check(module.BuildViewModel(false).Time == "30:00", "idle view follows the setting");
            module.Step(PomodoroField.Focus, -1);

            module.TogglePlay();
            Check(module.State is { Phase: PomodoroPhase.Focus, Running: true, Cycle: 1 }, "play starts a session");
            Check(module.Presentation.Visibility == CardVisibility.Normal, "active session shows its pod card");
            Check(File.Exists(path), "session persisted");
            Check(!module.Step(PomodoroField.Repeat, 1) && settings.Pomodoro.Repeat == 2, "steppers locked while active");
            var running = module.BuildViewModel(false);
            Check(running is { Running: true, Locked: true, ShowStop: true } && running.FillColor == PomodoroModule.FocusColor, "running view");

            module.SetHovered(true);
            Check(module.Presentation.Visibility == CardVisibility.Expanded, "hover expands");
            module.SetHovered(false);

            now = T0 + Min(10);
            module.TogglePlay();
            Check(!module.State.Running && module.BuildViewModel(false).Time == "15:00", "pause");
            Check(module.Presentation.Visibility == CardVisibility.Normal, "paused session stays visible");
            now = T0 + Min(20);
            module.TogglePlay();
            Check(module.State.Running && module.State.EndsUtc == T0 + Min(35), "resume");

            // Settings edits never touch a session in progress.
            settings.UpdatePomodoro(p => p.FocusMinutes = 50);
            Check(module.State.FocusMinutes == 25 && module.BuildViewModel(false).Time == "15:00", "session keeps its own lengths");
            settings.UpdatePomodoro(p => p.FocusMinutes = 25);

            now = T0 + Min(35);
            module.Evaluate();
            Check(module.State.Phase == PomodoroPhase.Break && module.BuildViewModel(false).FillColor == PomodoroModule.BreakColor, "break starts, green");
            Check(toasts.Count == 1 && toasts[0].Title == "Break time · Pod" && toasts[0].Body == "Focus 1 of 2 done.\n5-minute break.", "break toast");

            now = T0 + Min(40);
            module.Evaluate();
            Check(module.State is { Phase: PomodoroPhase.AwaitingFocus, Cycle: 2 }, "waits after the break");
            Check(module.Presentation.Visibility == CardVisibility.Normal && module.BuildViewModel(false) is { Time: "25:00", CurrentCycle: 2, FillFraction: 0, Running: false }, "waiting card");
            var waiting = toasts.Last();
            Check(waiting.Title == "Break's over · Pod" && waiting.Actions.Single().Action == "start-focus", "break's over toast with Start focus");

            module.HandleToastAction("start-focus", "await-7");
            Check(module.State.Phase == PomodoroPhase.AwaitingFocus, "stale toast ignored");
            now = T0 + Min(41);
            module.HandleToastAction("start-focus", waiting.Key);
            Check(module.State is { Phase: PomodoroPhase.Focus, Cycle: 2, Running: true } && removed.Contains(waiting.Key), "toast starts focus and is withdrawn");

            // Restart mid-session: the closed app catches up on the wall clock with one toast.
            module.Stop();
            int before = toasts.Count;
            now = T0 + Min(41) + Min(26);
            module = new PomodoroModule(services);
            module.Start();
            Check(module.State.Phase == PomodoroPhase.Idle && toasts.Count == before + 1 && toasts.Last().Title == "Session complete · Pod", "restart catches up and finishes the session");
            Check(toasts.Last().Body == "2 focus sessions done.", "complete toast text");
            Check(!File.Exists(path), "finished session clears its state");
            Check(module.Presentation.Visibility == CardVisibility.Hidden, "card closes when the session ends");

            // Stop button and disabling mid-session.
            module.TogglePlay();
            module.StopSession();
            Check(module.State.Phase == PomodoroPhase.Idle && module.Presentation.Visibility == CardVisibility.Hidden, "stop ends the session");
            module.TogglePlay();
            settings.PomodoroEnabled = false;
            Check(module.State.Phase == PomodoroPhase.Idle && module.Presentation.Visibility == CardVisibility.Hidden, "disabling stops the session");

            // Demo states never persist or toast.
            int toastCount = toasts.Count;
            module.ShowDemo(PomodoroDemoKind.FocusRunning);
            Check(module.Presentation.Visibility == CardVisibility.Normal && module.BuildViewModel(false).Time == "16:12", "demo shows the sketch state");
            module.TogglePlay();
            Check(module.IsDemo && !File.Exists(path) && toasts.Count == toastCount, "demo is inert");
            module.StopDemo();
            Check(module.Presentation.Visibility == CardVisibility.Hidden, "demo ends");
        }
        finally
        {
            module.Stop();
            settings.UpdatePomodoro(p => { p.Enabled = false; p.FocusMinutes = 25; p.BreakMinutes = 5; p.Repeat = 3; });
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
