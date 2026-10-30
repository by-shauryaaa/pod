using System;
using System.Diagnostics;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;

namespace AgyPet.State;

// Decides when the always-on display shows, and times peeks for the tray and top-centre triggers (docs/aod-plan.md).
public sealed class AodController
{
    private readonly Func<TimeSpan> _clock;
    private readonly DispatcherTimer? _timer;
    private bool _pointerOver, _pointerVisited;
    private TimeSpan _deadline;

    public AodController(Func<TimeSpan>? clock = null, bool useTimer = true)
    {
        if (clock == null)
        {
            var watch = Stopwatch.StartNew();
            clock = () => watch.Elapsed;
        }
        _clock = clock;
        if (useTimer)
        {
            _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (_, _) => Tick();
        }
    }

    public bool IsPeeking { get; private set; }
    public event EventHandler? Changed;

    public static bool ShouldShow(AodSettings settings, bool peeking, bool cardsVisible, bool drawerOpen, bool locked, bool fullscreen, bool hasMinis) =>
        settings.Enabled && hasMinis && !cardsVisible && !drawerOpen && !locked && !fullscreen
        && (settings.Trigger == AodTrigger.Always || peeking);

    // Starts a peek, or keeps one going (the cursor resting on the top edge re-arms it).
    public void Peek()
    {
        if (!IsPeeking) _pointerVisited = _pointerOver;
        Arm();
        if (IsPeeking) return;
        IsPeeking = true;
        _timer?.Start();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // The tray icon toggles: a second click hides it again.
    public void TogglePeek()
    {
        if (IsPeeking) EndPeek();
        else Peek();
    }

    public void EndPeek()
    {
        _timer?.Stop();
        if (!IsPeeking) return;
        IsPeeking = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetPointerOver(bool over)
    {
        if (_pointerOver == over) return;
        _pointerOver = over;
        if (over) _pointerVisited = true;
        else if (IsPeeking) Arm();
    }

    public bool IsMiniExpanded { get; private set; }

    public void SetMiniExpanded(bool expanded)
    {
        if (IsMiniExpanded == expanded) return;
        IsMiniExpanded = expanded;
        // Collapsing doesn't re-arm: the deadline set when the pointer left still applies, so the mini and the AOD go together.
        if (expanded) _pointerVisited = true;
    }

    // Holds while the pointer is over the AOD or a mini is expanded; otherwise 3 s after it left, or 5 s if it never arrived.
    public void Tick()
    {
        if (IsPeeking && !_pointerOver && !IsMiniExpanded && _clock() >= _deadline) EndPeek();
    }

    private void Arm()
    {
        double ms = _pointerVisited ? PodVisualSpec.AodPeekAfterLeaveMs : PodVisualSpec.AodPeekUnvisitedMs;
        var deadline = _clock() + TimeSpan.FromMilliseconds(ms);
        if (!IsPeeking || deadline > _deadline) _deadline = deadline;
    }
}
