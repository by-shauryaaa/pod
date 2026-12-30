using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls;

// Draws the letters and icons in SystemShapes at any weight, by mixing their stored cuts. Nothing is kept: a shape is
// written into a geometry the caller reuses.
//
// A shape is: contours, points, cuts; an advance per cut; the last point of each contour; whether each point is on the
// curve; then x, y of every point for each cut. Outlines are TrueType's: quadratic curves, y up, non-zero filling.
internal static class ShapeBlend
{
    // Letters: 100, 250, 400, 650, 900.
    private static ReadOnlySpan<double> LetterWeights => new double[] { 100, 250, 400, 650, 900 };
    private const int Cuts = 5;

    private static void MixLetter(double weight, Span<double> mix)
    {
        mix.Clear();
        var weights = LetterWeights;
        weight = Math.Clamp(weight, weights[0], weights[^1]);
        int i = 0;
        while (i < weights.Length - 2 && weight > weights[i + 1]) i++;
        double t = (weight - weights[i]) / (weights[i + 1] - weights[i]);
        (mix[i], mix[i + 1]) = (1 - t, t);
    }

    // Icons: outlined at 100 and 400, then filled at 100, 400 and 700.
    private static void MixIcon(double weight, double fill, Span<double> mix)
    {
        weight = Math.Clamp(weight, 100, 700);
        fill = Math.Clamp(fill, 0, 1);
        double outlined = (weight - 100) / 300, filled = weight <= 400 ? outlined : (weight - 400) / 300;
        mix[0] = (1 - fill) * (1 - outlined);
        mix[1] = (1 - fill) * outlined;
        mix[2] = weight <= 400 ? fill * (1 - filled) : 0;
        mix[3] = fill * (weight <= 400 ? filled : 1 - filled);
        mix[4] = weight <= 400 ? 0 : fill * filled;
    }

    // How wide a letter is, in ems.
    public static double LetterAdvance(char c, double weight)
    {
        Span<double> mix = stackalloc double[Cuts];
        MixLetter(weight, mix);
        var shape = SystemShapes.Data[SystemShapes.Letter(c)..];
        double advance = 0;
        for (int cut = 0; cut < Cuts; cut++) advance += mix[cut] * shape[3 + cut];
        return advance / SystemShapes.LetterEm;
    }

    // The letter with its baseline at 0, 0.
    public static void WriteLetter(StreamGeometry into, char c, double weight, double size)
    {
        Span<double> mix = stackalloc double[Cuts];
        MixLetter(weight, mix);
        Write(into, SystemShapes.Letter(c), mix, size / SystemShapes.LetterEm, 0, 0);
    }

    // The icon centred on 0, 0.
    public static void WriteIcon(StreamGeometry into, int icon, double weight, double fill, double size)
    {
        Span<double> mix = stackalloc double[Cuts];
        MixIcon(weight, fill, mix);
        Write(into, icon, mix, size / SystemShapes.IconEm, -size / 2, size / 2);
    }

    private static void Write(StreamGeometry into, int start, ReadOnlySpan<double> mix, double scale, double left, double baseline)
    {
        var shape = SystemShapes.Data[start..];
        int contours = shape[0], points = shape[1], cuts = shape[2];
        var ends = shape.Slice(3 + cuts, contours);
        var onCurve = shape.Slice(3 + cuts + contours, points);
        var places = shape[(3 + cuts + contours + points)..];

        Span<Point> at = stackalloc Point[points];
        for (int p = 0; p < points; p++)
        {
            double x = 0, y = 0;
            if (cuts == 1) (x, y) = (places[p * 2], places[p * 2 + 1]);
            else
                for (int cut = 0; cut < cuts; cut++)
                {
                    if (mix[cut] == 0) continue;
                    int i = (cut * points + p) * 2;
                    x += mix[cut] * places[i];
                    y += mix[cut] * places[i + 1];
                }
            at[p] = new Point(left + x * scale, baseline - y * scale);
        }

        into.FillRule = FillRule.Nonzero;
        using var pen = into.Open();
        int first = 0;
        foreach (short last in ends)
        {
            Contour(pen, at[first..(last + 1)], onCurve[first..(last + 1)]);
            first = last + 1;
        }
    }

    // Between two off-curve points there's an on-curve one halfway that isn't stored.
    private static void Contour(StreamGeometryContext pen, ReadOnlySpan<Point> at, ReadOnlySpan<short> onCurve)
    {
        int count = at.Length;
        if (count < 2) return;
        int from = 0;
        while (from < count && onCurve[from] == 0) from++;
        Point begin = from < count ? at[from] : Middle(at[^1], at[0]);
        if (from == count) from = count - 1;
        pen.BeginFigure(begin, isFilled: true, isClosed: true);
        for (int step = 1; step <= count; step++)
        {
            int i = (from + step) % count;
            if (onCurve[i] != 0) { if (step < count) pen.LineTo(at[i], false, false); continue; }
            int next = (i + 1) % count;
            bool ends = onCurve[next] != 0;
            Point to = step == count ? begin : ends ? at[next] : Middle(at[i], at[next]);
            pen.QuadraticBezierTo(at[i], to, false, false);
            if (ends) step++;
        }
    }

    private static Point Middle(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
}
