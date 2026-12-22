using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Modules;

namespace AgyPet.Controls;

// The All modules drawer: a row of circles inside the pod's black shell. Pointing at one stretches it, resting on it
// opens it, and nothing beside an open card moves. The shell stays one row tall; the open card hangs out of it.
public sealed class PodLauncherView : Canvas
{
    private const double StretchDelayMs = 60, EntryMs = 420, EntryStaggerMs = 40;

    private readonly List<DrawerCircle> _circles = new();
    private readonly DispatcherTimer _stretchTimer = new() { Interval = TimeSpan.FromMilliseconds(StretchDelayMs) };
    private readonly DispatcherTimer _openTimer = new() { Interval = TimeSpan.FromMilliseconds(PodVisualSpec.HoverExpandDelayMs) };
    private readonly Stopwatch _entryClock = new();
    private DrawerCircle? _pointed;

    public IReadOnlyList<DrawerCircle> Circles => _circles;
    public DrawerCircle? Stretched => _circles.FirstOrDefault(c => c.IsStretched);
    public DrawerCircle? OpenCircle => _circles.FirstOrDefault(c => c.IsOpen);
    public FrameworkElement? AccessView => OpenCircle?.OpenView;
    // True while a file or image is being dragged out of an open card.
    public bool IsDragging { get; private set; }
    public double MaxOpenHeight { get; set; } = double.PositiveInfinity;
    public bool IsAnimating => _entryClock.IsRunning || _circles.Any(c => c.IsAnimating);

    public double CurrentWidth => ShellWidth(c => c.Width);
    public double TargetWidth => ShellWidth(c => c.TargetWidth);
    // How far down the tallest circle reaches, now or once it settles.
    public double HangHeight => PodVisualSpec.CardInsetY
        + _circles.Select(c => Math.Max(c.Height, c.TargetHeight)).DefaultIfEmpty(DrawerCircle.Size).Max() + PodVisualSpec.CardInsetY;

    public event Action<string>? StretchRequested;
    public event Action<string>? OpenRequested;

    public PodLauncherView()
    {
        _stretchTimer.Tick += (_, _) =>
        {
            _stretchTimer.Stop();
            if (_pointed is not { IsMouseOver: true } circle) return;
            StretchRequested?.Invoke(circle.Module.Id);
            _openTimer.Start();
        };
        _openTimer.Tick += (_, _) =>
        {
            _openTimer.Stop();
            if (_pointed is { IsMouseOver: true } circle) OpenRequested?.Invoke(circle.Module.Id);
        };
        AddHandler(DragDrop.QueryContinueDragEvent, new QueryContinueDragEventHandler((_, e) =>
            IsDragging = !e.EscapePressed && e.KeyStates.HasFlag(DragDropKeyStates.LeftMouseButton)), handledEventsToo: true);
    }

    // Keeps the circles that are still there, so an open card survives another mod being switched on or off.
    public void ShowModules(IReadOnlyList<IPodCardModule> modules)
    {
        if (_circles.Select(c => c.Module).SequenceEqual(modules)) return;
        bool opening = _circles.Count == 0;
        foreach (var gone in _circles.Where(c => !modules.Contains(c.Module)).ToArray())
        {
            _circles.Remove(gone);
            Children.Remove(gone);
            gone.Release();
        }
        var kept = _circles.ToDictionary(c => c.Module);
        _circles.Clear();
        foreach (var module in modules)
        {
            if (!kept.TryGetValue(module, out var circle)) Children.Add(circle = Create(module));
            _circles.Add(circle);
        }
        if (opening && PodMotion.Morphs) { _entryClock.Restart(); TickEntry(); }
        Place();
    }

    private DrawerCircle Create(IPodCardModule module)
    {
        var circle = new DrawerCircle(module);
        circle.OpenRequested += c => { StopTimers(); OpenRequested?.Invoke(c.Module.Id); };
        circle.MouseEnter += (_, _) =>
        {
            StopTimers();
            _pointed = circle;
            if (!circle.IsOpen) _stretchTimer.Start();
        };
        circle.MouseLeave += (_, _) => { if (_pointed == circle) { StopTimers(); _pointed = null; } };
        return circle;
    }

    private void StopTimers() { _stretchTimer.Stop(); _openTimer.Stop(); }

    public void Refresh(string? moduleId = null)
    {
        foreach (var circle in _circles.ToArray())
        {
            circle.MaxOpenHeight = MaxOpenHeight;
            if (moduleId == null || circle.Module.Id == moduleId) circle.Refresh();
        }
    }

    // At most one circle is stretched, and only a stretched one is open. Null leaves a plain row of circles.
    public void Stretch(string? id, bool open)
    {
        foreach (var circle in _circles.Where(c => c.Module.Id != id).ToArray()) circle.Stretch(false);
        if (_circles.FirstOrDefault(c => c.Module.Id == id) is not { } target) return;
        target.MaxOpenHeight = MaxOpenHeight;
        target.Stretch(true);
        target.Open(open);
    }

    public void Clear()
    {
        StopTimers();
        _pointed = null;
        IsDragging = false;
        _entryClock.Reset();
        // Letting go of a mod makes it publish, which can come back here; by then the row is already empty.
        var gone = _circles.ToArray();
        _circles.Clear();
        Children.Clear();
        foreach (var circle in gone) circle.Release();
    }

    public double CurrentOffset(DrawerCircle circle) => Offset(circle, c => c.Width);
    public double TargetOffset(DrawerCircle circle) => Offset(circle, c => c.TargetWidth);

    private double Offset(DrawerCircle circle, Func<DrawerCircle, double> width) =>
        PodVisualSpec.CardInsetX + _circles.TakeWhile(c => c != circle).Sum(c => width(c) + PodVisualSpec.CardGap);

    private double ShellWidth(Func<DrawerCircle, double> width) => _circles.Count == 0 ? 0
        : 2 * PodVisualSpec.CardInsetX + _circles.Sum(width) + PodVisualSpec.CardGap * (_circles.Count - 1);

    public bool Tick()
    {
        bool animating = false;
        foreach (var circle in _circles) animating |= circle.Tick();
        TickEntry();
        Place();
        return animating || _entryClock.IsRunning;
    }

    private void Place()
    {
        double x = PodVisualSpec.CardInsetX;
        foreach (var circle in _circles)
        {
            SetLeft(circle, x);
            SetTop(circle, PodVisualSpec.CardInsetY);
            SetZIndex(circle, circle.Height > DrawerCircle.Size ? 1 : 0);
            x += circle.Width + PodVisualSpec.CardGap;
        }
    }

    // The circles drop in from the screen's edge, one just after another.
    private void TickEntry()
    {
        if (!_entryClock.IsRunning) return;
        double ms = _entryClock.Elapsed.TotalMilliseconds;
        for (int i = 0; i < _circles.Count; i++)
        {
            double p = Math.Clamp((ms - i * EntryStaggerMs) / EntryMs, 0, 1);
            double t = 1 + 2.2 * Math.Pow(p - 1, 3) + 1.2 * Math.Pow(p - 1, 2), scale = 0.6 + 0.4 * t;
            _circles[i].RenderTransformOrigin = new Point(0.5, 0.5);
            _circles[i].RenderTransform = p >= 1 ? Transform.Identity
                : new MatrixTransform(scale, 0, 0, scale, 0, -PodVisualSpec.ShellHeight * (1 - t));
        }
        if (ms >= EntryMs + EntryStaggerMs * (_circles.Count - 1)) _entryClock.Reset();
    }
}
