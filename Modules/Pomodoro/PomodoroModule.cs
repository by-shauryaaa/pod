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
        Schedule();
        Raise();
    }

    public void Stop()
    {
        if (!_started) return;
        _started = false;
        _timer?.Stop();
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
        Notify(result.Transitions[^1], _state, now);
        if (result.Transitions[^1] == PomodoroTransition.SessionComplete) SessionCompleted?.Invoke(this, finished);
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
            if (_demo == null && (!IsEnabled || !s.IsActive)) return CardPresentation.Hidden;
            var visibility = _hovered || (_demo != null && _demoExpanded) ? CardVisibility.Expanded : CardVisibility.Normal;
            return new CardPresentation(visibility, Surface, $"{visibility}|{s.Phase}|{s.Running}|{s.Cycle}");
        }
    }

    public PomodoroViewModel BuildViewModel(bool expanded)
    {
        var s = State;
        var settings = Settings;
        var now = Services.Now();
        if (!s.IsActive)
        {
            return new PomodoroViewModel(expanded, PomodoroEngine.Format(TimeSpan.FromMinutes(settings.FocusMinutes)), 0, FocusColor,
                Running: false, settings.Repeat, CurrentCycle: 1, settings.FocusMinutes, settings.BreakMinutes, settings.Repeat,
                Locked: false, ShowStop: false,
                $"Pomodoro ready: {settings.FocusMinutes}-minute focus, {settings.BreakMinutes}-minute break, {settings.Repeat} cycles");
        }

        var remaining = PomodoroEngine.RemainingAt(s, now);
        string time = PomodoroEngine.Format(remaining);
        string status = s.Phase switch
        {
            PomodoroPhase.AwaitingFocus => $"Ready for focus {s.Cycle} of {s.Repeat}",
            PomodoroPhase.Break => $"Break {s.Cycle} of {s.Repeat} · {time} left{(s.Running ? "" : " · paused")}",
            _ => $"Focus {s.Cycle} of {s.Repeat} · {time} left{(s.Running ? "" : " · paused")}"
        };
        return new PomodoroViewModel(expanded, time, PomodoroEngine.FractionRemaining(s, now),
            s.Phase == PomodoroPhase.Break ? BreakColor : FocusColor, s.Running, s.Repeat, s.Cycle,
            s.FocusMinutes, s.BreakMinutes, s.Repeat, Locked: true, ShowStop: true, status);
    }

    private PomodoroCardView CreateView()
    {
        var view = new PomodoroCardView();
        view.PlayPauseRequested += (s, e) => TogglePlay();
        view.StopRequested += (s, e) => StopSession();
        view.FullscreenRequested += (s, e) => OpenFullscreen();
        view.StepRequested += (s, e) => Step(e.Field, e.Direction);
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
            PomodoroDemoKind.BreakRunning => new PomodoroState(PomodoroPhase.Break, 1, true, now + TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(200), 25, 5, 3),
            PomodoroDemoKind.AwaitingFocus => new PomodoroState(PomodoroPhase.AwaitingFocus, 2, false, null, TimeSpan.FromMinutes(25), 25, 5, 3),
            _ => null
        };
        _timer ??= CreateTimer();
        Schedule();
        Raise();
    }

    public void StopDemo()
    {
        if (_demo == null && !_demoMiniFocus) return;
        _demo = null;
        _demoExpanded = false;
        _demoMiniFocus = false;
        Schedule();
        Raise();
    }

    #endregion

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
