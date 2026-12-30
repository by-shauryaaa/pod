namespace AgyPet.Controls;

// CSS-style animation values, so a mockup's timings can be used as they are.
internal readonly record struct Bezier(double X1, double Y1, double X2, double Y2)
{
    public static readonly Bezier EaseIn = new(.42, 0, 1, 1), EaseOut = new(0, 0, .58, 1), EaseInOut = new(.42, 0, .58, 1),
        Out = new(.2, .8, .2, 1), Spring = new(.3, 1.6, .5, 1), Linear = new(0, 0, 1, 1);

    public double At(double x)
    {
        if (x <= 0) return 0;
        if (x >= 1) return 1;
        double low = 0, high = 1, t = x;
        for (int i = 0; i < 24; i++)
        {
            double at = Curve(X1, X2, t);
            if (Math.Abs(at - x) < 1e-5) break;
            if (at < x) low = t; else high = t;
            t = (low + high) / 2;
        }
        return Curve(Y1, Y2, t);
    }

    private static double Curve(double a, double b, double t) => 3 * a * t * (1 - t) * (1 - t) + 3 * b * t * t * (1 - t) + t * t * t;
}

internal static class Keyframes
{
    // How far along an animation is; an easing can overshoot 1.
    public static double Progress(double ms, double delay, double duration, Bezier ease) => ease.At((ms - delay) / duration);

    // The value at p, from pairs of when and what. Before the first and after the last it carries on in a line.
    public static double Value(double p, ReadOnlySpan<double> stops)
    {
        int i = 0;
        while (i + 4 < stops.Length && p >= stops[i + 2]) i += 2;
        double from = stops[i], to = stops[i + 2];
        return stops[i + 1] + (stops[i + 3] - stops[i + 1]) * (p - from) / (to - from);
    }

    public static double Mix(double from, double to, double p) => from + (to - from) * p;
}
