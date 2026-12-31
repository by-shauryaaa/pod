using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Notifications;
using AgyPet.Modules.Minis;

namespace AgyPet.Modules.Pomodoro;

// Replaceable dependencies, so tests can run the module against a fake clock and fake toasts.
public sealed class PomodoroServices
{
    public Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.UtcNow;
    public string StatePath { get; init; } = PomodoroStateStore.DefaultPath;
    public Action<string, string, string, IReadOnlyList<ToastNotificationService.ToastAction>, DateTimeOffset> ShowToast { get; init; } =
        (key, title, body, actions, expires) => ToastNotificationService.ShowModuleToast(PomodoroModule.ModuleId, key, title, body, actions, expires,
            c => c.Pomodoro.Enabled && c.Pomodoro.NotificationsEnabled);
    public Action<string> RemoveToast { get; init; } = key => ToastNotificationService.RemoveModuleToast(PomodoroModule.ModuleId, key);
    public bool UseToastRouting { get; init; } = true;
}

public enum PomodoroDemoKind
{
    Idle,
    IdleExpanded,
    FocusRunning,
    FocusPaused,
    BreakRunning,
    AwaitingFocus,
    BreakStarts,
    RunningExpanded,
    MiniFocus
}

// A focus timer at width S. Idle → no pod card (reach it from All modules); a session in
// progress (running, paused or waiting for the next focus) shows its card in the pod.
public sealed class PomodoroModule : IPodCardModule, IPodModuleAccess, IModuleLifecycle, IMiniSource
{
    public const string ModuleId = "pomodoro";
    public static readonly Color Surface = PodPalette.White;
    public static readonly Color FocusColor = PodVisualSpec.PodOrange;
    public static readonly Color BreakColor = PodVisualSpec.Malachite;
    private const string AwaitToastPrefix = "await-";

    private PomodoroStateStore _store;
    private PomodoroState _state = PomodoroState.Idle;
    private PomodoroState? _demo;
    private bool _demoExpanded;
    private bool _demoMiniFocus;
    private DispatcherTimer? _timer;
    private DispatcherTimer? _doneTimer;
    private PomodoroMoment? _moment;
    private bool _hovered;
    private bool _started;
    private readonly FocusMini _focusMini;

    public PomodoroModule(PomodoroServices? services = null)
    {
        Services = services ?? new PomodoroServices();
        _store = new PomodoroStateStore(Services.StatePath);
        _focusMini = new FocusMini(this);
        SettingsService.Instance.PropertyChanged += OnSettingsChanged;
    }

    public PomodoroServices Services { get; private set; }

    // Tests swap in fakes before Start.
    public void UseServices(PomodoroServices services)
    {
        Services = services;
        _store = new PomodoroStateStore(services.StatePath);
    }

    public string Id => ModuleId;
    public string Name => "Pomodoro";
    public string Description => "Focus timer with breaks";
    public bool HasSettings => true;
    public NormalPodSize NormalSize => NormalPodSize.Small;

    public bool IsEnabled
    {
        get => SettingsService.Instance.PomodoroEnabled;
        set => SettingsService.Instance.PomodoroEnabled = value;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? PresentationChanged;
    // The last period ran out (not Stop). Carries the session as it was, for the full screen's Done view.
    public event EventHandler<PomodoroState>? SessionCompleted;

    private Views.PomodoroFullscreenWindow? _fullscreen;
    public Views.PomodoroFullscreenWindow? Fullscreen => _fullscreen;

    // Opens (or brings back) the full-screen timer while a session is in progress.
    public void OpenFullscreen()
    {
        if (!State.IsActive) return;
        if (_fullscreen != null) { _fullscreen.Activate(); return; }
        _fullscreen = new Views.PomodoroFullscreenWindow(this);
        _fullscreen.Closed += (_, _) => _fullscreen = null;
        _fullscreen.Show();
        _fullscreen.Activate();
    }

    public PomodoroState State => _demo ?? _state;
    public bool IsDemo => _demo != null || _demoMiniFocus;
    public bool IsSessionActive => _state.IsActive;
    public bool IsDemoMiniFocus => _demoMiniFocus;
    public FocusMini Mini => _focusMini;
    public IReadOnlyList<IMiniProvider> Minis => new IMiniProvider[] { _focusMini };

    // The word that has the card right now, if a period just changed.
    public PomodoroMoment? Moment => _moment is { } m && m.Age < PomodoroMoment.Length ? m : null;
    // The session has ended, and its card stays just long enough to say so.
    private bool SaysDone => _demo == null && !_state.IsActive && _moment is { Age: < PomodoroMoment.DoneShown };

    private static PomodoroSettings Settings => SettingsService.Instance.Pomodoro;
    private static PomodoroOptions Options => new(Settings.AutoStartFocusAfterBreak, Settings.BreakAfterLastFocus);

    #region Lifecycle

    public void Start()
    {
        if (_started) return;
        _started = true;
        _state = _store.Load();
        if (Services.UseToastRouting) ToastNotificationService.SubscribeModule(ModuleId, HandleToastAction);
        _timer ??= CreateTimer();
        // Catch up on the wall clock (app closed or PC asleep); notify only the latest change.
        AdvanceNow();
        _moment = null; // it happened while pod was closed
        Schedule();
        Raise();
    }

    public void Stop()
    {
        if (!_started) return;
        _started = false;
        _timer?.Stop();
        _doneTimer?.Stop();
        _store.Save(_state);
        if (Services.UseToastRouting) ToastNotificationService.UnsubscribeModule(ModuleId, HandleToastAction);
    }

    private DispatcherTimer CreateTimer()
    {
        var timer = new DispatcherTimer();
        timer.Tick += (s, e) => Evaluate();
        return timer;
    }

    // One timer tick: cross any finished period, then refresh the display.
    public void Evaluate()
    {
        AdvanceNow();
        Schedule();
        Raise();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsService.PomodoroEnabled))
        {
            // Settings confirms before disabling during a session.
            if (!IsEnabled && _state.IsActive) StopSession();
            OnPropertyChanged(nameof(IsEnabled));
            Raise();
        }
        else if (e.PropertyName == nameof(SettingsService.Pomodoro))
        {
            Raise();
        }
    }

    #endregion

    #region Session

    private void AdvanceNow()
    {
        var now = Services.Now();
        var result = PomodoroEngine.Advance(_state, now, Options);
        if (result.Transitions.Count == 0) return;
        var finished = _state;
        _state = result.State;
        Persist();
        if (!_state.IsActive) _hovered = false;
        Say(result.Transitions[^1]);
        Notify(result.Transitions[^1], _state, now);
        if (result.Transitions[^1] == PomodoroTransition.SessionComplete) SessionCompleted?.Invoke(this, finished);
    }

    private void Say(PomodoroTransition transition)
    {
        if (!PodMotion.Decorative) { _moment = null; return; }
        _moment = Changeover(transition);
        if (transition != PomodoroTransition.SessionComplete) return;
        if (_doneTimer == null)
        {
            _doneTimer = new DispatcherTimer();
            _doneTimer.Tick += (_, _) => { _doneTimer.Stop(); Raise(); };
        }
        _doneTimer.Stop();
        _doneTimer.Interval = TimeSpan.FromMilliseconds(PomodoroMoment.DoneShown + 15);
        _doneTimer.Start();
    }

    private static PomodoroMoment Changeover(PomodoroTransition transition)
    {
        double now = MotionElement.Time();
        return transition switch
        {
            PomodoroTransition.BreakStarted => new("break", BreakColor, now),
            PomodoroTransition.FocusStarted => new("focus", FocusColor, now),
            PomodoroTransition.AwaitingFocus => new("ready?", FocusColor, now),
            _ => new("done", FocusColor, now)
        };
    }

    private void Notify(PomodoroTransition transition, PomodoroState s, DateTimeOffset now)
    {
        var expires = now + TimeSpan.FromHours(1);
        var none = Array.Empty<ToastNotificationService.ToastAction>();
        switch (transition)
        {
            case PomodoroTransition.BreakStarted:
                Services.ShowToast($"break-{s.Cycle}", "Break time · Pod",
                    $"Focus {s.Cycle} of {s.Repeat} done.\n{s.BreakMinutes}-minute break.", none, expires);
                break;
            case PomodoroTransition.FocusStarted:
                Services.ShowToast($"focus-{s.Cycle}", "Focus time · Pod", $"Focus {s.Cycle} of {s.Repeat} started.", none, expires);
                break;
            case PomodoroTransition.AwaitingFocus:
                Services.ShowToast(AwaitToastPrefix + s.Cycle, "Break's over · Pod", $"Ready for focus {s.Cycle} of {s.Repeat}.",
                    new[] { new ToastNotificationService.ToastAction("Start focus", "start-focus") }, expires);
                break;
            case PomodoroTransition.SessionComplete:
                Services.ShowToast("complete", "Session complete · Pod",
                    $"{s.Repeat} focus session{(s.Repeat == 1 ? "" : "s")} done.", none, expires);
                break;
        }
    }

    public void TogglePlay()
    {
        if (_demo != null) return;
        var now = Services.Now();
        AdvanceNow();
        var before = _state;
        _state = PomodoroEngine.TogglePlay(_state, now, Settings.FocusMinutes, Settings.BreakMinutes, Settings.Repeat);
        if (before.Phase == PomodoroPhase.AwaitingFocus) Services.RemoveToast(AwaitToastPrefix + before.Cycle);
        Persist();
        Schedule();
        Raise();
    }

    public void StopSession()
    {
        if (_demo != null) return;
        if (_state.Phase == PomodoroPhase.AwaitingFocus) Services.RemoveToast(AwaitToastPrefix + _state.Cycle);
        _state = PomodoroState.Idle;
        _hovered = false;
        _moment = null;
        Persist();
        Schedule();
        Raise();
    }

    // "Start focus" from a toast only acts if that same cycle is still waiting.
    public void HandleToastAction(string action, string key)
    {
        if (action != "start-focus" || _demo != null) return;
        AdvanceNow();
        if (_state.Phase == PomodoroPhase.AwaitingFocus && key == AwaitToastPrefix + _state.Cycle) TogglePlay();
    }

    // Steppers change the saved defaults; they're locked while a session is in progress.
    public bool Step(PomodoroField field, int direction)
    {
        if (_state.IsActive || _demo != null) return false;
        SettingsService.Instance.UpdatePomodoro(p =>
        {
            switch (field)
            {
                case PomodoroField.Focus: p.FocusMinutes = PomodoroSettings.StepFocus(p.FocusMinutes, direction); break;
                case PomodoroField.Break: p.BreakMinutes = PomodoroSettings.StepBreak(p.BreakMinutes, direction); break;
                case PomodoroField.Repeat: p.Repeat = PomodoroSettings.StepRepeat(p.Repeat, direction); break;
            }
        });
        return true;
    }

    // The same defaults, dragged to a value.
    public bool Set(PomodoroField field, int value)
    {
        if (_state.IsActive || _demo != null) return false;
        var now = Settings;
        int to = field == PomodoroField.Focus ? PomodoroSettings.SnapFocus(value) : value;
        if (to == field switch { PomodoroField.Focus => now.FocusMinutes, PomodoroField.Break => now.BreakMinutes, _ => now.Repeat }) return true;
        SettingsService.Instance.UpdatePomodoro(p =>
        {
            if (field == PomodoroField.Focus) p.FocusMinutes = to;
            else if (field == PomodoroField.Break) p.BreakMinutes = to;
            else p.Repeat = to;
            p.Normalize();
        });
        return true;
    }

    private void Persist()
    {
        if (_state.IsActive) _store.Save(_state);
        else _store.Delete();
    }

    private void Schedule()
    {
        if (_timer == null) return;
        _timer.Stop();
        var now = Services.Now();
        var next = PomodoroEngine.NextTick(State, now);
        if (next == null) return;
        var wait = next.Value - now;
        if (wait < TimeSpan.FromMilliseconds(20)) wait = TimeSpan.FromMilliseconds(20);
        // Land just after the boundary so the display has already changed.
        _timer.Interval = wait + TimeSpan.FromMilliseconds(15);
        _timer.Start();
    }

    #endregion

    #region Presentation

    private void Raise()
    {
        PresentationChanged?.Invoke(this, EventArgs.Empty);
        _focusMini?.NotifyChanged();
    }

    public CardPresentation Presentation
    {
        get
        {
            if (_demoMiniFocus) return CardPresentation.Hidden;
            var s = State;
            if (_demo == null && (!IsEnabled || !s.IsActive && !SaysDone)) return CardPresentation.Hidden;
            var visibility = _hovered && !SaysDone || (_demo != null && _demoExpanded) ? CardVisibility.Expanded : CardVisibility.Normal;
            // The card moves from one period to the next by itself, so only opening it swaps the content.
            return new CardPresentation(visibility, Surface, visibility.ToString());
        }
    }

    public PomodoroViewModel BuildViewModel(bool expanded)
    {
        var s = State;
        var settings = Settings;
        var now = Services.Now();
        if (!s.IsActive)
        {
            return new PomodoroViewModel(expanded, PomodoroPhase.Idle, PomodoroEngine.Format(TimeSpan.FromMinutes(settings.FocusMinutes)), 0, FocusColor,
                Running: false, settings.Repeat, CurrentCycle: 1, settings.FocusMinutes, settings.BreakMinutes, settings.Repeat,
                Locked: false, ShowStop: false,
                $"Pomodoro ready: {settings.FocusMinutes}-minute focus, {settings.BreakMinutes}-minute break, {settings.Repeat} cycles",
                Moment: Moment);
        }

        var remaining = PomodoroEngine.RemainingAt(s, now);
        string time = PomodoroEngine.Format(remaining);
        string status = s.Phase switch
        {
            PomodoroPhase.AwaitingFocus => $"Ready for focus {s.Cycle} of {s.Repeat}",
            PomodoroPhase.Break => $"Break {s.Cycle} of {s.Repeat} · {time} left{(s.Running ? "" : " · paused")}",
            _ => $"Focus {s.Cycle} of {s.Repeat} · {time} left{(s.Running ? "" : " · paused")}"
        };
        string round = $"{(s.Phase == PomodoroPhase.Break ? "Break" : "Focus")} {s.Cycle} of {s.Repeat}";
        string next = s.Phase == PomodoroPhase.AwaitingFocus ? "Press play" : s.Running ? $"Ends {(now + remaining).ToLocalTime().DateTime.ToShortTimeString()}" : "Paused";
        return new PomodoroViewModel(expanded, s.Phase, time, PomodoroEngine.FractionRemaining(s, now),
            s.Phase == PomodoroPhase.Break ? BreakColor : FocusColor, s.Running, s.Repeat, s.Cycle,
            s.FocusMinutes, s.BreakMinutes, s.Repeat, Locked: true, ShowStop: true, status,
            round, next, LastSeconds: s.Running && remaining <= TimeSpan.FromSeconds(10), Moment);
    }

    private PomodoroCardView CreateView()
    {
        var view = new PomodoroCardView();
        view.PlayPauseRequested += (s, e) => TogglePlay();
        view.StopRequested += (s, e) => StopSession();
        view.FullscreenRequested += (s, e) => OpenFullscreen();
        view.StepRequested += (s, e) => Step(e.Field, e.Direction);
        view.SetRequested += (s, e) => Set(e.Field, e.Value);
        return view;
    }

    public FrameworkElement CreateContentView() => CreateView();

    public void ApplyContent(FrameworkElement view)
    {
        if (view is PomodoroCardView card) card.Apply(BuildViewModel(Presentation.Visibility == CardVisibility.Expanded));
    }

    public void SetHovered(bool hovered)
    {
        _hovered = hovered;
        Raise();
    }

    // The card's own buttons act; a background click does nothing.
    public void OnCardClicked() { }

    // All modules drawer
    public Geometry LauncherIcon => MaterialSymbols.Nutrition;
    public Color LauncherColor => State.IsActive && State.Phase == PomodoroPhase.Break ? BreakColor : FocusColor;
    // Its card is also its home state: idle, it is ready to start.
    public CardPresentation? DrawerCard => IPodModuleAccess.LiveCard(this) ?? new CardPresentation(CardVisibility.Normal, Surface, "idle");

    public void ApplyDrawerCard(FrameworkElement view, bool expanded)
    {
        if (view is PomodoroCardView card) card.Apply(BuildViewModel(expanded));
    }

    #endregion

    #region Demo

    public void ShowDemo(PomodoroDemoKind kind)
    {
        var now = Services.Now();
        var running = new PomodoroState(PomodoroPhase.Focus, 2, true, now + TimeSpan.FromSeconds(16 * 60 + 12), TimeSpan.FromSeconds(16 * 60 + 12), 25, 5, 3);
        _demoExpanded = kind is PomodoroDemoKind.IdleExpanded or PomodoroDemoKind.RunningExpanded;
        _demoMiniFocus = kind is PomodoroDemoKind.MiniFocus;
        _demo = kind switch
        {
            PomodoroDemoKind.Idle or PomodoroDemoKind.IdleExpanded => PomodoroState.Idle with
            {
                FocusMinutes = Settings.FocusMinutes, BreakMinutes = Settings.BreakMinutes, Repeat = Settings.Repeat
            },
            PomodoroDemoKind.FocusRunning or PomodoroDemoKind.RunningExpanded => running,
            PomodoroDemoKind.FocusPaused => running with { Running = false, EndsUtc = null },
            PomodoroDemoKind.BreakStarts => new PomodoroState(PomodoroPhase.Break, 1, true, now + TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 25, 5, 3),
            PomodoroDemoKind.BreakRunning => new PomodoroState(PomodoroPhase.Break, 1, true, now + TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(200), 25, 5, 3),
            PomodoroDemoKind.AwaitingFocus => new PomodoroState(PomodoroPhase.AwaitingFocus, 2, false, null, TimeSpan.FromMinutes(25), 25, 5, 3),
            _ => null
        };
        _moment = kind == PomodoroDemoKind.BreakStarts && PodMotion.Decorative ? Changeover(PomodoroTransition.BreakStarted) : null;
        _timer ??= CreateTimer();
        Schedule();
        Raise();
    }

    public void StopDemo()
    {
        if (_demo == null && !_demoMiniFocus) return;
        _demo = null;
        _moment = null;
        _demoExpanded = false;
        _demoMiniFocus = false;
        Schedule();
        Raise();
    }

    #endregion

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
