using System;

namespace AgyPet.Controls.Snow;

// The frost pattern for one end of the pod, drawn once into arrays: feathery crystals growing in from the rounded end
// and the top and bottom edges, over a soft haze. Each pixel knows how strong it is and the frost level it appears at.
// x runs inward from the end of the shell. Keeps the middle, where the text is, nearly clear.
public sealed class FrostField
{
    public const double Length = 440, ShellHeight = PodVisualSpec.ShellHeight, Radius = ShellHeight / 2;
    // Over this much change in level, a pixel goes from bare to frozen.
    public const double Fade = .1;

    public readonly int Width, Height;
    public readonly float[] Line, Haze, LineBirth, HazeBirth;
    private readonly double _scale, _reach;
    private readonly Random _rng;

    // scale: pixels per DIP. reach: how far the frost comes in from this end, 1 being normal.
    public FrostField(double scale, double reach, int seed)
    {
        _scale = scale; _reach = reach; _rng = new Random(seed);
        Width = (int)Math.Ceiling(Length * scale);
        Height = (int)Math.Round(ShellHeight * scale);
        int n = Width * Height;
        Line = new float[n]; Haze = new float[n]; LineBirth = new float[n]; HazeBirth = new float[n];
        DrawHaze();
        DrawCrystals();
    }

    private double Rnd(double a, double b) => a + _rng.NextDouble() * (b - a);
    private static double Sat(double v) => Math.Clamp(v, 0, 1);
    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    // How far inside the shell's outline a point is, in DIPs.
    public static double Depth(double x, double y) =>
        x < Radius ? Radius - Math.Sqrt((x - Radius) * (x - Radius) + (y - Radius) * (y - Radius)) : Math.Min(y, ShellHeight - y);

    // Frost is faint over the middle of the pod, more so away from its ends.
    private static double Guard(double x, double y) =>
        1 - Sat((Depth(x, y) - 5) / 6) * Lerp(.3, .86, Sat((x - 12) / 40));

    private void DrawHaze()
    {
        double p1 = Rnd(0, 6), p2 = Rnd(0, 6), p3 = Rnd(0, 6);
        for (int py = 0; py < Height; py++)
            for (int px = 0; px < Width; px++)
            {
                double x = (px + .5) / _scale, y = (py + .5) / _scale, d = Math.Max(0, Depth(x, y));
                double noise = .5 + .25 * Math.Sin(x * .31 + y * .17 + p1) + .15 * Math.Sin(x * .13 - y * .41 + p2) + .1 * Math.Sin(x * .77 + p3);
                double near = Sat(x / (70 * _reach));
                double depth = Lerp(9 * _reach, 2.8, near) * (.65 + .7 * noise);
                int i = py * Width + px;
                Haze[i] = (float)(Lerp(.62, .4, near) * Math.Exp(-d / depth) * (.75 + .25 * noise) * (1 - .4 * Sat((d - 6) / 6)));
                HazeBirth[i] = (float)Math.Min(1 - Fade, .02 + .5 * Sat(x / (200 * _reach)) + .3 * Sat(d / 16) + .12 * noise);
            }
    }

    private void DrawCrystals()
    {
        // The rounded end: ferns from all round it, thickest at the two corners.
        int caps = (int)(30 * _reach);
        for (int k = 0; k < caps; k++)
        {
            double corner = _rng.NextDouble() < .5 ? 125 : 235;
            double th = (_rng.NextDouble() < .7 ? corner + Rnd(-30, 30) : Rnd(105, 255)) * Math.PI / 180;
            double x = Radius + Radius * Math.Cos(th), y = Radius + Radius * Math.Sin(th);
            double start = Rnd(.01, .3);
            Grow(x, y, th + Math.PI + Rnd(-.6, .6), Rnd(9, 25) * _reach, .5, .95, start, start + Rnd(.25, .5), 0);
        }
        // Long ferns sweeping along from the corners.
        for (int k = 0; k < (int)(7 * _reach); k++)
        {
            bool top = k % 2 == 0;
            double x = Rnd(10, 30), th = Math.Acos(Math.Clamp((x - Radius) / Radius, -1, 1));
            double y = x < Radius ? Radius - Radius * Math.Sin(th) : 0;
            if (!top) y = ShellHeight - y;
            double start = Rnd(.15, .4);
            Grow(x, y, (top ? 1 : -1) * Rnd(.12, .5), Rnd(22, 46) * _reach, .5, .9, start, start + .5, 0);
        }
        // Short ferns all along the top and bottom edges, later the further in they are.
        foreach (bool top in new[] { true, false })
            for (double x = 26; x < Length; x += Rnd(3.5, 9))
            {
                double near = 1 - Sat(x / (110 * _reach)), start = Math.Min(.75, .12 + .55 * Sat(x / (240 * _reach)) + Rnd(0, .12));
                double angle = Math.PI / 2 + Rnd(-.75, .75);
                Grow(x, top ? 0 : ShellHeight, top ? angle : -angle, Rnd(3, 7) + near * Rnd(0, 9), .42, .85, start, start + .2, 1);
            }
    }

    // One feather: a wandering stem with barbs at about 60° on both sides, and smaller barbs on those.
    private void Grow(double x, double y, double angle, double length, double width, double alpha, double birth0, double birth1, int depth)
    {
        double step = 1.7, done = 0;
        int side = _rng.Next(2) * 2 - 1;
        while (done < length)
        {
            double t = done / length;
            double nx = x + Math.Cos(angle) * step, ny = y + Math.Sin(angle) * step;
            if (Depth(nx, ny) < -1) return;
            Segment(x, y, nx, ny, width * (1 - .5 * t), alpha * (1 - .55 * t), Lerp(birth0, birth1, t));
            x = nx; y = ny; done += step;
            angle += Rnd(-.09, .09);
            if (depth < 2)
            {
                side = -side;
                double len = (length - done) * Rnd(.28, .5);
                if (len > 1.4)
                {
                    double b = Lerp(birth0, birth1, t) + .02;
                    Grow(x, y, angle + side * Rnd(.85, 1.15), len, width * .72, alpha * .72, b, b + (birth1 - birth0) * .4, depth + 1);
                }
            }
        }
    }

    private void Segment(double x0, double y0, double x1, double y1, double width, double alpha, double birth)
    {
        double half = width * _scale / 2;
        double ax = x0 * _scale, ay = y0 * _scale, bx = x1 * _scale, by = y1 * _scale;
        double dx = bx - ax, dy = by - ay, len2 = Math.Max(1e-6, dx * dx + dy * dy);
        // A line thinner than a pixel is drawn one pixel wide and fainter.
        double strength = Math.Min(1, half * 2 + .35), reach = Math.Max(half, .5) + .5;
        int l = Math.Max(0, (int)Math.Floor(Math.Min(ax, bx) - reach)), r = Math.Min(Width - 1, (int)Math.Ceiling(Math.Max(ax, bx) + reach));
        int t = Math.Max(0, (int)Math.Floor(Math.Min(ay, by) - reach)), b = Math.Min(Height - 1, (int)Math.Ceiling(Math.Max(ay, by) + reach));
        float born = (float)Math.Min(1 - Fade, birth);
        for (int py = t; py <= b; py++)
            for (int px = l; px <= r; px++)
            {
                double cx = px + .5, cy = py + .5;
                double u = Math.Clamp(((cx - ax) * dx + (cy - ay) * dy) / len2, 0, 1);
                double ex = cx - ax - u * dx, ey = cy - ay - u * dy;
                double cover = Math.Clamp(reach - Math.Sqrt(ex * ex + ey * ey), 0, 1);
                if (cover <= 0) continue;
                float a = (float)(cover * strength * alpha * Guard(cx / _scale, cy / _scale));
                int i = py * Width + px;
                if (a > Line[i]) { Line[i] = a; LineBirth[i] = born; }
            }
    }
}
