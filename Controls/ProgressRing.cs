using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls;

// One geometry update per sample; no animation or render-loop subscription.
public sealed class ProgressRing : FrameworkElement
{
    private static readonly Pen Track = FrozenPen(.15), Arc = FrozenPen(1);
    private Geometry? _arc;
    private Geometry _glyph = MaterialSymbols.Download;
    public double StartAngle { get; private set; }
    public double SweepAngle { get; private set; } = 90;
    public double ArcOpacity { get; private set; } = 1;
    public ProgressRing() { Width = Height = 24; }
    private static Pen FrozenPen(double opacity)
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), 0, 0, 0)), 2)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze(); return pen;
    }
    public void Apply(double angle, double sweep, double opacity, bool done)
    {
        if (_arc != null && StartAngle == angle && SweepAngle == sweep && ArcOpacity == opacity && (_glyph == MaterialSymbols.DownloadDone) == done) return;
        StartAngle = angle; SweepAngle = Math.Clamp(sweep, 0, 360); ArcOpacity = opacity;
        _glyph = done ? MaterialSymbols.DownloadDone : MaterialSymbols.Download;
        if (SweepAngle >= 360) _arc = new EllipseGeometry(new Point(12, 12), 11, 11);
        else
        {
            Point At(double degrees)
            { double r = (degrees - 90) * Math.PI / 180; return new(12 + 11 * Math.Cos(r), 12 + 11 * Math.Sin(r)); }
            var figure = new PathFigure { StartPoint = At(angle) };
            figure.Segments.Add(new ArcSegment(At(angle + SweepAngle), new Size(11, 11), 0, SweepAngle > 180, SweepDirection.Clockwise, true));
            _arc = new PathGeometry(new[] { figure });
        }
        _arc.Freeze(); InvalidateVisual();
    }
    protected override void OnRender(DrawingContext drawing)
    {
        drawing.DrawEllipse(null, Track, new Point(12, 12), 11, 11);
        if (_arc != null && SweepAngle > 0)
        { drawing.PushOpacity(ArcOpacity); drawing.DrawGeometry(null, Arc, _arc); drawing.Pop(); }
        Rect bounds = _glyph.Bounds;
        double scale = 14 / Math.Max(bounds.Width, bounds.Height);
        drawing.PushTransform(new MatrixTransform(scale, 0, 0, scale,
            12 - (bounds.Left + bounds.Width / 2) * scale, 12 - (bounds.Top + bounds.Height / 2) * scale));
        drawing.DrawGeometry(Brushes.Black, null, _glyph); drawing.Pop();
    }
}
