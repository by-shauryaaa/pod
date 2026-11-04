using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace AgyPet.Controls;

// The expanded card's seek bar (§8.3): 184 × 12 with a 184 × 6 track and an 8 × 12 thumb with a 2 px border
// in the card surface colour.
public sealed class MusicSeekBar : FrameworkElement
{
    public const double BarWidth = 184, BarHeight = 12, TrackHeight = 6, ThumbWidth = 8;
    private static readonly Brush TrackFill = Frozen(new SolidColorBrush(Color.FromArgb(102, 0, 0, 0)));
    private double _fraction;
    private double? _dragging;
    private double? _committed;
    private long _committedAt;
    private Brush _surfaceBrush = Brushes.Transparent;

    public double Fraction => _dragging ?? _fraction;
    public bool IsDragging => _dragging != null;
    public event Action<double>? SeekCommitted;

    public Brush SurfaceBrush
    {
        get => _surfaceBrush;
        set { _surfaceBrush = value; InvalidateVisual(); }
    }

    public MusicSeekBar()
    {
        Width = BarWidth;
        Height = BarHeight;
        Cursor = Cursors.Hand;
        Focusable = true;
        AutomationProperties.SetName(this, "Seek");
    }

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    public void Apply(double? fraction, bool canSeek, Brush? surfaceBrush = null)
    {
        if (surfaceBrush != null) _surfaceBrush = surfaceBrush;
        IsEnabled = canSeek;
        Opacity = canSeek ? 1 : 0.4;
        double next = Math.Clamp(fraction ?? 0, 0, 1);
        if (_committed is { } held)
        {
            if (Math.Abs(next - held) > 0.02 && Environment.TickCount64 - _committedAt < 2000) return;
            _committed = null;
        }
        if (Math.Abs(next - _fraction) < 0.0005) return;
        _fraction = next;
        if (_dragging == null) InvalidateVisual();
    }

    private double FractionAt(Point point) =>
        ActualWidth <= ThumbWidth ? 0 : Math.Clamp((point.X - ThumbWidth / 2) / (ActualWidth - ThumbWidth), 0, 1);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        e.Handled = true;
        if (!IsEnabled) return;
        _dragging = FractionAt(e.GetPosition(this));
        CaptureMouse();
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging == null) return;
        _dragging = FractionAt(e.GetPosition(this));
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        e.Handled = true;
        if (_dragging is not { } fraction) return;
        _dragging = null;
        ReleaseMouseCapture();
        Commit(fraction);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_dragging == null) return;
        _dragging = null;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double step = e.Key switch { Key.Left => -0.05, Key.Right => 0.05, _ => 0 };
        if (step == 0 || !IsEnabled) return;
        e.Handled = true;
        Commit(Math.Clamp(_fraction + step, 0, 1));
    }

    private void Commit(double fraction)
    {
        _fraction = fraction;
        _committed = fraction;
        _committedAt = Environment.TickCount64;
        InvalidateVisual();
        SeekCommitted?.Invoke(fraction);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double width = ActualWidth > 0 ? ActualWidth : BarWidth;
        double top = (BarHeight - TrackHeight) / 2;
        drawing.DrawRoundedRectangle(TrackFill, null, new Rect(0, top, width, TrackHeight), 2, 2);

        double thumbX = Fraction * (width - ThumbWidth);
        var pen = new Pen(_surfaceBrush, 2);
        pen.Freeze();
        drawing.DrawRoundedRectangle(Brushes.Black, pen, new Rect(thumbX + 1, 1, ThumbWidth - 2, BarHeight - 2), 2, 2);
    }
}
