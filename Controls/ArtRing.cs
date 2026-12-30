using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgyPet.Controls;

// Circular album art inside a progress arc (plan §4). The arc runs clockwise from 12 o'clock and is
// rebuilt only when it moves by a whole degree, so the 1 Hz updates stay one frozen geometry each.
// Sweep is what it does when the song has been scrobbled: the art turns once, the ring closes and a tick lands on it.
public sealed class ArtRing : MotionElement
{
    public const double DefaultSize = 32, ArtDiameter = 26, ArcRadius = 14.5, ArcThickness = 2.5;
    private static readonly Pen ArcPen = Frozen(new Pen(Brushes.Black, ArcThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    private static readonly Brush NoArtFill = Frozen(new SolidColorBrush(Color.FromArgb(26, 0, 0, 0)));
    private static readonly Brush PauseBadge = Frozen(new SolidColorBrush(Color.FromArgb(153, 0, 0, 0)));
    private Geometry? _arc;
    private int _arcDegrees = -1;
    private ImageBrush? _artBrush;

    public BitmapSource? Art { get; private set; }
    public double? Progress { get; private set; }
    public bool Paused { get; private set; }
    // Session count for the multi-app badge at the ring's 1:30 position; 0 or 1 draws none.
    public int Badge { get; private set; }
    private FormattedText? _badgeText;
    // Whole degrees of arc currently drawn (0–360), or -1 with no arc.
    public int ArcDegrees => _arcDegrees;

    public ArtRing() { Width = Height = DefaultSize; }

    public const double SweepMs = 2600;
    private double _sweepAt = double.NegativeInfinity;
    private bool _sweepMoves;
    private Brush _tick = Brushes.White;
    public bool IsSweeping => Now - _sweepAt < SweepMs;

    // moves false: only the tick, for people who turned animations off.
    public void Sweep(Color surface, bool moves)
    {
        (_sweepAt, _sweepMoves, _tick) = (Now, moves, PodPill.Frozen(surface));
        if (moves) MoveUntil(_sweepAt + SweepMs); else InvalidateVisual();
    }

    public void EndSweep() { _sweepAt = double.NegativeInfinity; InvalidateVisual(); }

    public void Apply(BitmapSource? art, double? progress, bool paused, int badge = 0)
    {
        int degrees = progress is { } p ? (int)Math.Round(Math.Clamp(p, 0, 1) * 360) : -1;
        if (ReferenceEquals(art, Art) && degrees == _arcDegrees && paused == Paused && badge == Badge) return;
        if (!ReferenceEquals(art, Art)) _artBrush = null;
        Art = art; Progress = progress; Paused = paused;
        if (badge != Badge)
        {
            Badge = badge;
            var typeface = new Typeface(TryFindResource("Geist") as FontFamily ?? new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            _badgeText = badge > 1 ? new FormattedText(badge > 9 ? "9+" : badge.ToString(System.Globalization.CultureInfo.InvariantCulture),
                System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 8, Brushes.White, null,
                TextFormattingMode.Display, VisualTreeHelper.GetDpi(this).PixelsPerDip) : null;
        }
        if (degrees != _arcDegrees)
        {
            _arcDegrees = degrees;
            double c = DefaultSize / 2;
            _arc = degrees > 0 ? RingGeometry.Arc(new Point(c, c), ArcRadius, 0, degrees) : null;
        }
        AutomationProperties.SetName(this, paused ? "Paused" : progress is { } value ? $"{value:P0} played" : "Playing");
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double c = DefaultSize / 2, r = ArtDiameter / 2;
        var center = new Point(c, c);
        double t = Now - _sweepAt;
        bool sweeping = t < SweepMs, turning = sweeping && _sweepMoves;
        if (Paused) drawing.PushOpacity(0.5);
        if (turning) drawing.PushTransform(new RotateTransform(360 * new Bezier(.5, 0, .2, 1).At(Math.Clamp(t / 620, 0, 1)), c, c));
        if (Art != null)
        {
            // Art keeps its aspect ratio (video thumbnails are 16:9), so the circle crops it to fill.
            _artBrush ??= Frozen(new ImageBrush(Art) { Stretch = Stretch.UniformToFill });
            drawing.DrawEllipse(_artBrush, null, center, r, r);
        }
        else
        {
            drawing.DrawEllipse(NoArtFill, null, center, r, r);
            DrawGlyph(drawing, MaterialSymbols.MusicNote, Brushes.Black, 16);
        }
        if (turning) drawing.Pop();
        if (turning && _arcDegrees >= 0)
        {
            double degrees = Keyframes.Value(t / SweepMs, [0, _arcDegrees, .16, 360, .88, 360, 1, _arcDegrees]);
            if (degrees > .5) drawing.DrawGeometry(null, ArcPen, RingGeometry.Arc(center, ArcRadius, 0, degrees));
        }
        else if (_arc != null) drawing.DrawGeometry(null, ArcPen, _arc);
        if (Paused) drawing.Pop();
        if (Paused)
        {
            drawing.DrawEllipse(PauseBadge, null, center, 8, 8);
            DrawGlyph(drawing, MaterialSymbols.Pause, Brushes.White, 10);
        }
        if (sweeping)
        {
            double land = !_sweepMoves ? 1 : t >= SweepMs - 260 ? 1 - Bezier.EaseIn.At(Math.Clamp((t - (SweepMs - 260)) / 200, 0, 1)) : t < 330 ? 0 : Bezier.Spring.At(Math.Clamp((t - 330) / 300, 0, 1));
            double weight = !_sweepMoves ? 500 : Keyframes.Value(Bezier.EaseInOut.At(Math.Clamp((t - 360) / 620, 0, 1)), [0, 100, .55, 700, 1, 500]);
            if (land > 0) drawing.DrawEllipse(Brushes.Black, null, center, r * land, r * land);
            Icon(drawing, SystemShapes.Check, weight, 1, 20, center, _tick, land);
        }
        if (_badgeText != null)
        {
            // On the ring at 45°, overlapping it like a notification dot.
            var at = new Point(c + ArcRadius * Math.Sqrt(0.5), c - ArcRadius * Math.Sqrt(0.5));
            drawing.DrawEllipse(Brushes.Black, null, at, 6, 6);
            drawing.DrawText(_badgeText, new Point(at.X - _badgeText.WidthIncludingTrailingWhitespace / 2, at.Y - _badgeText.Height / 2));
        }
    }

    private static void DrawGlyph(DrawingContext drawing, Geometry glyph, Brush fill, double size)
    {
        double c = DefaultSize / 2;
        Rect bounds = glyph.Bounds;
        double scale = size / Math.Max(bounds.Width, bounds.Height);
        drawing.PushTransform(new MatrixTransform(scale, 0, 0, scale,
            c - (bounds.Left + bounds.Width / 2) * scale, c - (bounds.Top + bounds.Height / 2) * scale));
        drawing.DrawGeometry(fill, null, glyph);
        drawing.Pop();
    }
}
