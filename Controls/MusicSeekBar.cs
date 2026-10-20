using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace AgyPet.Controls;

// The expanded card's seek bar (plan §4): a 6-high track with a 6 × 12 thumb and a 2 DIP gap either side.
// Pressing or dragging moves the thumb locally; the seek is sent once, on release. It handles its own
// mouse-down, so pressing it never starts a pod drag.
public sealed class MusicSeekBar : FrameworkElement
{
    public const double BarHeight = 12, TrackHeight = 6, ThumbWidth = 6, Gap = 2;
    private static readonly Brush TrackFill = Frozen(new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)));
    private double _fraction;
    private double? _dragging;
    // After a seek the app takes a moment to report its new position; until then (up to 2 s) keep the thumb
    // where it was released instead of jumping back.
    private double? _committed;
    private long _committedAt;

    public double Fraction => _dragging ?? _fraction;
    public bool IsDragging => _dragging != null;
    public event Action<double>? SeekCommitted;

    public MusicSeekBar()
    {
        Height = BarHeight;
        Cursor = Cursors.Hand;
        Focusable = true;
        AutomationProperties.SetName(this, "Seek");
    }

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    // A drag in progress keeps the thumb where the pointer is until release.
    public void Apply(double? fraction, bool canSeek)
    {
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
        _dragging = null; // Capture taken away (window deactivated): cancel without seeking.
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
        double width = ActualWidth, top = (BarHeight - TrackHeight) / 2, r = TrackHeight / 2;
        double thumbX = Fraction * (width - ThumbWidth);
        if (thumbX - Gap > 0)
            drawing.DrawRoundedRectangle(TrackFill, null, new Rect(0, top, Math.Max(r * 2, thumbX - Gap), TrackHeight), r, r);
        double after = thumbX + ThumbWidth + Gap;
        if (after < width)
            drawing.DrawRoundedRectangle(TrackFill, null, new Rect(Math.Min(after, width - r * 2), top, Math.Max(r * 2, width - after), TrackHeight), r, r);
        drawing.DrawRoundedRectangle(Brushes.Black, null, new Rect(thumbX, 0, ThumbWidth, BarHeight), 3, 3);
    }
}

// The expanded card's volume ring (plan §4): display only, so it never takes the pointer and a click on it
// counts as a click on the card.
public sealed class VolumeRing : FrameworkElement
{
    public const double Size = 36, Thickness = 3;
    private static readonly Pen TrackPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(77, 0, 0, 0)), Thickness));
    private static readonly Pen ArcPen = Frozen(new Pen(Brushes.Black, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    private Geometry? _arc;
    private FormattedText? _text;
    private double _pixelsPerDip = 1;

    public int Percent { get; private set; } = -1;
    public bool Muted { get; private set; }

    public VolumeRing() { Width = Height = Size; IsHitTestVisible = false; }

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    public void Apply(int percent, bool muted)
    {
        percent = Math.Clamp(percent, 0, 100);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (percent == Percent && muted == Muted && dpi == _pixelsPerDip) return;
        Percent = percent; Muted = muted; _pixelsPerDip = dpi;
        double c = Size / 2;
        _arc = percent > 0 ? RingGeometry.Arc(new Point(c, c), c - Thickness / 2, 0, percent * 3.6) : null;
        var typeface = new Typeface(TryFindResource("Geist") as FontFamily ?? new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        _text = new FormattedText(percent.ToString(System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, typeface, 14, Brushes.Black, null, TextFormattingMode.Display, dpi);
        AutomationProperties.SetName(this, muted ? "App volume muted" : $"App volume {percent} percent");
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double c = Size / 2;
        drawing.DrawEllipse(null, TrackPen, new Point(c, c), c - Thickness / 2, c - Thickness / 2);
        if (_arc != null) drawing.DrawGeometry(null, ArcPen, _arc);
        if (Muted)
        {
            Rect bounds = MaterialSymbols.VolumeOff.Bounds;
            double scale = 16 / Math.Max(bounds.Width, bounds.Height);
            drawing.PushTransform(new MatrixTransform(scale, 0, 0, scale, c - (bounds.Left + bounds.Width / 2) * scale, c - (bounds.Top + bounds.Height / 2) * scale));
            drawing.DrawGeometry(Brushes.Black, null, MaterialSymbols.VolumeOff);
            drawing.Pop();
        }
        else if (_text != null) drawing.DrawText(_text, new Point(c - _text.WidthIncludingTrailingWhitespace / 2, c - _text.Height / 2));
    }
}
