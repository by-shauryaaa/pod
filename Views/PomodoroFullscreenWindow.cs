using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Pomodoro;

namespace AgyPet.Views;

// The Pomodoro timer filling the monitor the pod is on. The session keeps running in the pod whether this is
// open or not; closing it (Esc, the corner icon) only leaves full screen.
public sealed class PomodoroFullscreenWindow : PodFullscreenWindow
{
    private readonly PomodoroModule _module;
    private readonly PomodoroFullscreenView _view = new();
    // Redraws the fill and digits between the module's once-a-second ticks, so the drain moves smoothly.
    private readonly DispatcherTimer _frameTimer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
    private PomodoroState? _finished;

    public PomodoroFullscreenWindow(PomodoroModule module) : base("Pomodoro", System.Windows.Media.Brushes.White)
    {
        _module = module;
        Content = _view;

        _view.PrimaryRequested += (_, _) => Primary();
        _view.SecondaryRequested += (_, _) => Secondary();
        _view.ExitRequested += (_, _) => Close();
        _frameTimer.Tick += (_, _) => Render();

        _module.PresentationChanged += ModuleChanged;
        _module.SessionCompleted += ModuleCompleted;
        Closed += (_, _) =>
        {
            _module.PresentationChanged -= ModuleChanged;
            _module.SessionCompleted -= ModuleCompleted;
            _frameTimer.Stop();
        };
        Render();
        UpdateControls(animate: false);
    }

    public PomodoroFullscreenView View => _view;
    public bool IsDone => _finished != null;

    protected override bool ControlsPinned => _view.Model is { } m && PomodoroFullscreenView.ControlsPinned(m);
    protected override void ShowControls(bool show, bool animate) => _view.SetControlsShown(show, animate);

    private void ModuleChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => { if (IsVisible || !IsLoaded) Render(); });

    // The session's last period ended: stay up on the Done screen instead of closing.
    private void ModuleCompleted(object? sender, PomodoroState finished) => Dispatcher.BeginInvoke(() =>
    {
        _finished = finished;
        Render();
    });

    public void Render()
    {
        var s = _module.State;
        if (_finished == null && !s.IsActive)
        {
            // Ended somewhere else (Stop in the pod, Pomodoro turned off).
            if (IsLoaded) Close();
            return;
        }
        if (_finished != null && s.IsActive) _finished = null; // Start again, from here or the pod.

        bool breakAfterLast = SettingsService.Instance.Pomodoro.BreakAfterLastFocus;
        var model = _finished is { } done
            ? PomodoroFullscreenModel.Done(done, breakAfterLast)
            : PomodoroFullscreenModel.FromState(s, _module.Services.Now(), breakAfterLast);
        bool pinnedBefore = ControlsPinned;
        _view.Apply(model, _module.Moment);

        if (model.Running) { if (!_frameTimer.IsEnabled) _frameTimer.Start(); }
        else _frameTimer.Stop();
        if (pinnedBefore != ControlsPinned) UpdateControls(animate: true);
    }

    // Public for tests: the filled button (or Space).
    public void Primary()
    {
        if (_finished != null) { Close(); return; }
        _module.TogglePlay();
    }

    // Public for tests: the outlined button.
    public void Secondary()
    {
        if (_finished != null)
        {
            _finished = null;
            _module.TogglePlay(); // idle → a new session with the saved settings
            return;
        }
        _module.StopSession(); // Render then closes the window
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Space) { Primary(); e.Handled = true; }
    }
}
