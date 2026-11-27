using System;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Controls;
using AgyPet.Modules.Minis;

namespace AgyPet.Views;

// The full-screen clock, opened from the AOD's expand_content button. Follows the Date & time mini's
// 12/24-hour choice. Only the close icon is interactive, and it shows on mouse movement.
public sealed class ClockFullscreenWindow : PodFullscreenWindow
{
    private readonly ClockFullscreenView _view = new();
    private readonly Func<DateTime> _now;
    // Checks twice a second, so the minute flips within half a second of the real one.
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public ClockFullscreenWindow(Func<DateTime>? now = null) : base("Clock", Brushes.Black)
    {
        _now = now ?? (() => DateTime.Now);
        Content = _view;
        _view.ExitRequested += (_, _) => Close();
        _tick.Tick += (_, _) => Render();
        Closed += (_, _) => _tick.Stop();
        Render();
        UpdateControls(animate: false);
        _tick.Start();
    }

    public ClockFullscreenView View => _view;

    protected override void ShowControls(bool show, bool animate) => _view.SetControlsShown(show, animate);

    public void Render() => _view.Apply(ClockFullscreenModel.From(_now(),
        DateTimeMini.Uses24Hour(DateTimeMini.CurrentTimeFormat, CultureInfo.CurrentCulture), CultureInfo.CurrentCulture));
}
