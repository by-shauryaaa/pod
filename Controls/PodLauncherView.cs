using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgyPet.Modules;

namespace AgyPet.Controls;

// The All modules drawer: a row of circles inside the pod's black shell. One of them, the leftmost to begin with, is
// always a pill; pointing at another makes that one the pill instead, and only a click opens a mod. The shell stays one row tall; the open card hangs out of it.
public sealed class PodLauncherView : Canvas
{
    // Long enough that sweeping across the row doesn't set it moving.
    private const double StretchDelayMs = 100, EntryMs = 160;

    private readonly List<DrawerCircle> _circles = new();
    private readonly DispatcherTimer _stretchTimer = new() { Interval = TimeSpan.FromMilliseconds(StretchDelayMs) };
    private readonly Stopwatch _entryClock = new();
    private readonly Stopwatch _frames = Stopwatch.StartNew();
    private DrawerCircle? _pointed;
    private Point _lastCursor;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    // Replaced by tests.
    internal Func<Point> CursorPosition { get; set; } = () => GetCursorPos(out var at) ? new Point(at.X, at.Y) : default;

    public IReadOnlyList<DrawerCircle> Circles => _circles;
    public DrawerCircle? Stretched => _circles.FirstOrDefault(c => c.IsStretched);
    public DrawerCircle? OpenCircle => _circles.FirstOrDefault(c => c.IsOpen);
    public FrameworkElement? AccessView => OpenCircle?.OpenView;
    // True while a file or image is being dragged out of an open card.
    public bool IsDragging { get; private set; }
    public double MaxOpenHeight { get; set; } = double.PositiveInfinity;
    public bool IsAnimating => _entryClock.IsRunning || _circles.Any(c => c.IsAnimating);

    // The time everything in the drawer is drawn at, taken once per frame.
    public TimeSpan Frame { get; private set; }
    public void BeginFrame() => Frame = _frames.Elapsed;

    public double CurrentWidth => ShellWidth(c => c.Width);
    public double TargetWidth => ShellWidth(c => c.TargetWidth);
    // The row as it first appeared, which decides where the drawer stands.
    public double RestWidth { get; private set; }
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
            if (_pointed is { } circle) StretchRequested?.Invoke(circle.Module.Id);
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
        if (Stretched == null && _circles.Count > 0)
        {
            _circles[0].Stretch(true);
            if (opening) _circles[0].SettleWidth();
        }
        RestWidth = TargetWidth;
        // The drawer often opens under the pointer; that isn't pointing at anything yet.
        if (opening) _lastCursor = CursorPosition();
        if (opening && PodMotion.Morphs) { _entryClock.Restart(); TickEntry(); }
        Place();
    }

    private DrawerCircle Create(IPodCardModule module)
    {
        var circle = new DrawerCircle(module);
        circle.OpenRequested += c => { _stretchTimer.Stop(); OpenRequested?.Invoke(c.Module.Id); };
        circle.MouseEnter += (_, _) => PointAt(circle);
        circle.MouseMove += (_, _) => PointAt(circle);
        circle.MouseLeave += (_, _) => { if (_pointed == circle) { _stretchTimer.Stop(); _pointed = null; } };
        return circle;
    }

    // Only a pointer that really moved counts: a circle sliding under a still one doesn't take over.
    private void PointAt(DrawerCircle circle)
    {
        var cursor = CursorPosition();
        if (cursor == _lastCursor) return;
        _lastCursor = cursor;
        if (_pointed == circle) return;
        _pointed = circle;
        _stretchTimer.Stop();
        if (!circle.IsStretched) _stretchTimer.Start();
    }

    public void Refresh(string? moduleId = null)
    {
        foreach (var circle in _circles.ToArray())
        {
            circle.MaxOpenHeight = MaxOpenHeight;
            if (moduleId == null || circle.Module.Id == moduleId) circle.Refresh();
        }
    }

    // Exactly one circle is stretched, and only that one can be open. Null means the leftmost.
    public void Stretch(string? id, bool open)
    {
        if ((_circles.FirstOrDefault(c => c.Module.Id == id) ?? _circles.FirstOrDefault()) is not { } target) return;
        foreach (var circle in _circles.Where(c => c != target).ToArray()) circle.Stretch(false);
        target.MaxOpenHeight = MaxOpenHeight;
        target.Stretch(true);
        target.Open(open);
    }

    public void Clear()
    {
        _stretchTimer.Stop();
        _pointed = null;
        IsDragging = false;
        _entryClock.Reset();
        Opacity = 1;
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
        BeginFrame();
        bool animating = false;
        foreach (var circle in _circles) animating |= circle.Tick(Frame);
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

    // The circles fade in where they stand.
    private void TickEntry()
    {
        if (!_entryClock.IsRunning) return;
        double p = Math.Min(1, _entryClock.Elapsed.TotalMilliseconds / EntryMs);
        Opacity = DrawerCircle.EaseOut(p);
        if (p >= 1) _entryClock.Reset();
    }
}
