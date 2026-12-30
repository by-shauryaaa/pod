using System.Windows;
using System.Windows.Media;
using static AgyPet.Controls.Keyframes;

namespace AgyPet.Controls;

// Dictation's own icon: sound waves in the shape of lips. The one icon drawn for pod, on Material Symbols' 960 grid with the same round ends.
// As a control it says one word whenever it appears, bar after bar, and then rests.
public sealed class WaveLips : MotionElement
{
    private const double BarWidth = 112, WordMs = 760, PerBar = 55;
    // Left to right: the middle of a bar, its top and its bottom.
    private static readonly (double X, double Top, double Bottom)[] Bars =
        [(120, -640, -464), (300, -760, -280), (480, -696, -184), (660, -760, -280), (840, -640, -464)];

    public static Geometry Still { get; } = Shape(_ => 1);

    private readonly double _size;
    private double _start = double.NegativeInfinity;

    // size: how wide it is.
    public WaveLips(double size)
    {
        _size = Width = Height = size;
        HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
        IsVisibleChanged += (_, _) => { if (IsVisible) Speak(); };
    }

    public void Speak()
    {
        if (!PodMotion.Decorative) return;
        _start = Now;
        MoveUntil(_start + WordMs + (Bars.Length - 1) * PerBar);
    }

    // How open a bar is, 0 to 1, this long after its turn came: open, half shut, open, half shut, open.
    internal static double OpenAt(double ms)
    {
        ReadOnlySpan<double> stops = [0, .05, 160, 1, 300, .35, 460, 1, 580, .6, WordMs, 1];
        if (ms <= 0) return stops[1];
        for (int i = 2; i < stops.Length; i += 2)
            if (ms < stops[i]) return Mix(stops[i - 1], stops[i + 1], Bezier.EaseInOut.At((ms - stops[i - 2]) / (stops[i] - stops[i - 2])));
        return 1;
    }

    private static Geometry Shape(Func<int, double> open)
    {
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        const double r = BarWidth / 2;
        using (var pen = shape.Open())
            for (int i = 0; i < Bars.Length; i++)
            {
                var (x, top, bottom) = Bars[i];
                double middle = (top + bottom) / 2, half = Math.Max(0, (bottom - top) * open(i) / 2 - r);
                pen.BeginFigure(new Point(x - r, middle - half), true, true);
                pen.ArcTo(new Point(x + r, middle - half), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
                pen.LineTo(new Point(x + r, middle + half), false, false);
                pen.ArcTo(new Point(x - r, middle + half), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            }
        return Frozen(shape);
    }

    protected override void OnRender(DrawingContext draw)
    {
        double ms = Now - _start;
        var box = Still.Bounds;
        double scale = _size / box.Width;
        draw.PushTransform(new MatrixTransform(scale, 0, 0, scale, _size / 2 - (box.X + box.Width / 2) * scale, _size / 2 - (box.Y + box.Height / 2) * scale));
        draw.DrawGeometry(Brushes.Black, null, ms >= WordMs + (Bars.Length - 1) * PerBar ? Still : Shape(i => OpenAt(ms - i * PerBar)));
        draw.Pop();
    }
}
