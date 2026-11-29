using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AgyPet.Views;

// A borderless window filling the monitor the pod is on (taskbar included). Its controls show while
// ControlsPinned, or for a moment after the mouse moves; the pointer hides with them. Esc closes it.
public abstract class PodFullscreenWindow : Window
{
    public static readonly TimeSpan ControlsIdleDelay = TimeSpan.FromSeconds(2.5);

    private readonly DispatcherTimer _idleTimer = new() { Interval = ControlsIdleDelay };
    private Point? _lastPointer;

    protected PodFullscreenWindow(string title, Brush background)
    {
        Title = title;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = true;
        Background = background;
        WindowStartupLocation = WindowStartupLocation.Manual;

        // Open on the pod's monitor: start inside it, then maximise (borderless, so it covers the taskbar too).
        if (Application.Current?.MainWindow is { IsLoaded: true } pod && !ReferenceEquals(pod, this))
        {
            Left = pod.Left + 8;
            Top = pod.Top + 8;
        }
        Width = 400; Height = 300;
        SourceInitialized += (_, _) => WindowState = WindowState.Maximized;

        _idleTimer.Tick += (_, _) => { _idleTimer.Stop(); UpdateControls(animate: true); };
        Closed += (_, _) => _idleTimer.Stop();
    }

    // Controls that stay up regardless of the pointer (a paused timer, say).
    protected virtual bool ControlsPinned => false;

    protected abstract void ShowControls(bool show, bool animate);

    protected void UpdateControls(bool animate)
    {
        bool show = ControlsPinned || _idleTimer.IsEnabled;
        ShowControls(show, animate);
        Cursor = show ? null : Cursors.None;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        // Windows sends a move when the window appears or the content changes under a still pointer; ignore those.
        var at = e.GetPosition(this);
        if (_lastPointer is { } last && (at - last).Length < 2) return;
        _lastPointer = at;
        _idleTimer.Stop();
        _idleTimer.Start();
        UpdateControls(animate: true);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape) { Close(); e.Handled = true; }
    }
}
