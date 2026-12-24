using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Modules.Dictation;

namespace AgyPet.Controls;

// One moment of the dictation card. Since is seconds in this state, Clock seconds on a clock that never restarts,
// LevelAgo how loud the voice was that many seconds ago (0 to 1), Press how far the round button is pushed in, Faint how far the
// ear has leaned in because the voice is hard to hear (0 to 1).
public readonly record struct DictationFace(DictationPhase Phase, double Since, double Clock, Func<double, double> LevelAgo, double Press = 0, double Faint = 0);

// Draws the card's face: Big mouth or Lines. The numbers are those of docs/mockups/dictation-big-mouth.html and
// dictation-faint.html, and the origin is
// the card's centre. "still" is for reduced motion: it follows the voice but nothing moves by itself.
public static class DictationFaces
{
    // The face lands first, then the button.
    public const double ButtonDelay = 0.5, ButtonX = 30, ButtonSize = 32;

    private static readonly Brush Ink = Brushes.Black, Tooth = Brushes.White, Pink = Frozen(new SolidColorBrush(PodPalette.Pink));
    private static readonly Pen Lip = Round(Ink, 7), Tick = Round(Ink, 4), Thin = Round(Ink, 2.4), Gap = Round(Pink, 6), Wobble = Round(Ink, 6.5), EarLine = Round(Ink, 2.8);
    private static readonly Geometry EarShape = Frozen(Geometry.Parse("M-7,-3 C-7,-8 -3.5,-11 .5,-11 5,-11 8,-7.5 8,-3.5 8,1.5 3.8,2.6 2.8,6.6 1.8,10.6 -3.4,11.4 -5,7.4 M-2.6,-3 C-2.6,-5.4 -1,-6.8 .6,-6.8 2.6,-6.8 3.8,-5.2 3.8,-3.4 3.8,-.6 .4,-.2 -.6,2.6").Clone());
    private static readonly Geometry Frown = Curve(new(-18, 6), new(0, -12), new(18, 6));

    public static bool HasButton(DictationPhase phase) => phase is DictationPhase.NoSound or DictationPhase.Problem or DictationPhase.NotPasted or DictationPhase.Copied;

    // Nothing will move any more until the state changes.
    public static bool IsSettled(DictationFace f, bool still) => f.Phase switch
    {
        DictationPhase.Listening => false,
        DictationPhase.Working => still,
        _ => still || f.Since > 1.05
    };

    public static void Draw(DrawingContext c, DictationLook look, DictationFace f, bool still)
    {
        if (HasButton(f.Phase)) { DrawWithButton(c, look, f, still); return; }
        if (f.Phase == DictationPhase.Listening && f.Faint > 0) { Strain(c, look, still ? f with { Faint = 1 } : f, still); return; }
        if (look == DictationLook.Lines) DrawLines(c, f, still);
        else DrawMouth(c, f, still);
    }

    private static void DrawMouth(DrawingContext c, DictationFace f, bool still)
    {
        switch (f.Phase)
        {
            case DictationPhase.Listening:
                double l = f.LevelAgo(0);
                Gape(c, 82 - l * 5 + (still ? 0 : Math.Sin(f.Clock * 9) * l * 3), 5 + 20 * Math.Pow(l, .85) + (still ? 0 : Math.Sin(f.Clock * 3) * .5));
                break;
            case DictationPhase.Working: Chew(c, still ? 0 : f.Clock * 11); break;
            case DictationPhase.Done: Grin(c, f.Since, still); break;
            case DictationPhase.Cancelled:
                double w = Mix(76, 13, still ? 1 : Ease(f.Since / .25));
                c.DrawRoundedRectangle(Ink, null, Centred(w, 7), 3.5, 3.5);
                break;
        }
    }

    // No sound, Not pasted and Copied: the same face makes room for the button.
    private static void DrawWithButton(DrawingContext c, DictationLook look, DictationFace f, bool still)
    {
        bool copied = f.Phase == DictationPhase.Copied, faint = f.Phase == DictationPhase.NotPasted && f.Faint > 0, unheard = f.Phase is DictationPhase.NoSound or DictationPhase.Problem;
        double t = copied || still ? 9 : f.Since - ButtonDelay;
        if (look == DictationLook.BigMouth)
        {
            c.PushTransform(new TranslateTransform(-17 * Ease(t / .25), 0));
            if (copied) { c.PushTransform(new ScaleTransform(.6, .6)); Grin(c, f.Since, still); c.Pop(); }
            else if (unheard) c.DrawGeometry(null, Lip, Frown);
            else if (faint) Squiggle(c, 0, 4.5);
            else Grit(c);
            c.Pop();
        }
        else if (t < 0) { Bars(c, (_, _) => 3); return; }
        else
        {
            c.PushOpacity(Ease(t / .2));
            c.PushTransform(new TranslateTransform(-20, 0));
            if (unheard) MicOff(c);
            else if (faint) c.DrawGeometry(null, EarLine, EarShape);
            else Clipboard(c, cross: !copied);
            c.Pop();
            c.Pop();
        }
        if (t <= 0) return;
        double size = (still ? 1 : Math.Min(1.06, Spring(t / .3))) * (1 - f.Press * .08), icon = 18 * (copied && !still ? Spring(f.Since / .25) : 1);
        if (size <= 0) return;
        c.PushTransform(new TranslateTransform(ButtonX, 0));
        c.PushTransform(new ScaleTransform(size, size));
        c.DrawEllipse(Ink, null, default, ButtonSize / 2, ButtonSize / 2);
        if (icon > 0) Icon(c, copied ? MaterialSymbols.Check : unheard ? MaterialSymbols.Refresh : MaterialSymbols.ContentCopy, icon);
        c.Pop();
        c.Pop();
    }

    // Listening, but the voice is hard to hear: a wobbly mouth (or dots) makes room for an ear that leans in.
    private static void Strain(DrawingContext c, DictationLook look, DictationFace f, bool still)
    {
        double room = Ease(f.Faint), level = f.LevelAgo(0);
        c.PushTransform(new TranslateTransform(-14 * room, 0));
        if (look == DictationLook.Lines)
            Bars(c, (_, i) => 3 + 5 * level * (.5 + .5 * Math.Sin(i * 2.4 + (still ? 0 : f.Clock * 11))), a => a > 3 ? 1 - room : 1);
        else if (f.Faint < .3) c.DrawRoundedRectangle(Ink, null, Centred(Mix(80, 44, f.Faint / .3), 6.5), 3.25, 3.25);
        else Squiggle(c, still ? 0 : f.Clock * 5, 4.5 * Ease((f.Faint - .3) / .7) * (.6 + .4 * level));
        c.Pop();
        double size = still ? 1 : Spring((f.Faint - .35) / .65);
        if (size <= 0) return;
        c.PushTransform(new TranslateTransform(29, 0));
        c.PushTransform(new ScaleTransform(size, size));
        c.PushTransform(new RotateTransform(still ? 0 : Math.Sin(f.Clock * 3.2) * .16 * 180 / Math.PI));
        c.DrawGeometry(null, EarLine, EarShape);
        c.Pop(); c.Pop(); c.Pop();
    }

    private static void Squiggle(DrawingContext c, double phase, double height)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
            for (int i = 0; i <= 24; i++)
            {
                double u = i / 24.0;
                var p = new Point((u - .5) * 38, Math.Sin(u * Math.PI * 3 + phase) * height);
                if (i == 0) g.BeginFigure(p, false, false);
                else g.LineTo(p, true, true);
            }
        c.DrawGeometry(null, Wobble, Frozen(shape));
    }

    private static void Gape(DrawingContext c, double w, double h)
    {
        double r = Math.Min(13, h / 2), open = Math.Clamp((h - 8) / 12, 0, 1);
        c.DrawRoundedRectangle(Ink, null, Centred(w, h), r, r);
        if (open <= 0) return;
        c.PushClip(new RectangleGeometry(Centred(w, h), r, r));
        for (int i = 0; i < 5; i++) c.DrawRoundedRectangle(Tooth, null, new Rect(-27.5 + i * 11 + .5, -h / 2 - 4, 10, 4 + 7 * open), 2.5, 2.5);
        c.PushClip(new RectangleGeometry(new Rect(-w / 2, -h / 2, w, h - 2.5))); // keeps a black lower lip
        c.DrawEllipse(Pink, null, new Point(0, h / 2 + 1), 20, 10.5 * open);
        c.Pop();
        c.Pop();
    }

    private static void Chew(DrawingContext c, double a)
    {
        double x = Math.Sin(a) * 6, bend = Math.Cos(a) * 7, half = 19 - Math.Abs(Math.Sin(a)) * 4;
        c.DrawGeometry(null, Lip, Curve(new(x - half, -bend * .3), new(x, bend), new(x + half, -bend * .3 + Math.Sin(a) * 3)));
    }

    private static void Grin(DrawingContext c, double t, bool still)
    {
        double g = still ? 1 : Spring(t / .28), w = Mix(46, 80, g), h = Math.Max(6, 27 * g);
        c.DrawGeometry(Ink, null, Smile(Centred(w, h), 7, Math.Min(18, h / 2)));
        if (h > 9)
        {
            var teeth = Smile(Centred(w - 6, h - 6), 4, Math.Min(15, h / 2 - 3));
            c.DrawGeometry(Tooth, null, teeth);
            c.PushClip(teeth);
            c.DrawRectangle(Ink, null, new Rect(-w / 2, -.25, w, 1.5));
            for (int i = -3; i <= 3; i++) c.DrawRectangle(Ink, null, new Rect(i * 10.5 - .75, -h, 1.5, h * 2));
            c.Pop();
        }
        if (still || t is <= .22 or >= .92) return;
        double r = 6.5 * Math.Sin((t - .22) / .7 * Math.PI);
        c.DrawGeometry(Ink, null, Star(33, -9, r + 2.6));
        c.DrawGeometry(Tooth, null, Star(33, -9, r));
    }

    private static void Grit(DrawingContext c)
    {
        c.DrawRoundedRectangle(Ink, null, Centred(48, 17), 6, 6);
        var teeth = new RectangleGeometry(Centred(43, 12), 3.5, 3.5);
        c.DrawGeometry(Tooth, null, teeth);
        c.PushClip(teeth);
        c.DrawRectangle(Ink, null, new Rect(-24, -.75, 48, 1.5));
        for (int i = -2; i <= 2; i++) c.DrawRectangle(Ink, null, new Rect(i * 8.6 - .75, -9, 1.5, 18));
        c.Pop();
    }

    private static void DrawLines(DrawingContext c, DictationFace f, bool still)
    {
        switch (f.Phase)
        {
            case DictationPhase.Listening:
                Bars(c, (a, i) => 3 + 21 * f.LevelAgo(a * .05) * (.62 + .38 * Math.Sin(i * 2.4 + (still ? 0 : f.Clock * 11))) * (1 - .5 * (a / 6.0) * (a / 6.0)));
                break;
            case DictationPhase.Working:
                double at = f.Clock * 1.5 % 1 * 18 - 9;
                Bars(c, (_, i) => still ? 6 : 3 + (Math.Abs(at - i) < 3.5 ? 8 * Math.Pow(Math.Max(0, Math.Cos((at - i) * .45)), 6) : 0));
                break;
            case DictationPhase.Done:
                double left = 28 * (still ? 1 : Ease(f.Since / .3));
                Point from = new(-9, 0), corner = new(-3, 6.5), end = new(9, -6);
                double first = (corner - from).Length, second = (end - corner).Length;
                var tick = new StreamGeometry();
                using (var g = tick.Open())
                {
                    g.BeginFigure(from, false, false);
                    g.LineTo(from + (corner - from) * Math.Min(1, left / first), true, true);
                    if (left > first) g.LineTo(corner + (end - corner) * Math.Min(1, (left - first) / second), true, true);
                }
                if (left > 0) c.DrawGeometry(null, Tick, Frozen(tick));
                break;
            case DictationPhase.Cancelled:
                Bars(c, (_, _) => 3, a => still ? 0 : Math.Clamp(1.6 - f.Since * 3 - (6 - a) * .1, 0, 1));
                break;
        }
    }

    // height and opacity get how far the bar is from the middle.
    private static void Bars(DrawingContext c, Func<int, int, double> height, Func<int, double>? opacity = null)
    {
        for (int i = -6; i <= 6; i++)
        {
            double h = height(Math.Abs(i), i);
            if (opacity != null) c.PushOpacity(opacity(Math.Abs(i)));
            c.DrawRoundedRectangle(Ink, null, new Rect(i * 6 - 1.5, -h / 2, 3, h), 1.5, 1.5);
            if (opacity != null) c.Pop();
        }
    }

    private static void MicOff(DrawingContext c)
    {
        c.DrawRoundedRectangle(Ink, null, new Rect(-3.5, -10, 7, 12.5), 3.5, 3.5);
        var stand = new StreamGeometry();
        using (var g = stand.Open())
        {
            g.BeginFigure(new Point(7, -1), false, false);
            g.ArcTo(new Point(-7, -1), new Size(7, 7), 0, false, SweepDirection.Clockwise, true, true);
            g.BeginFigure(new Point(0, 6), false, false);
            g.LineTo(new Point(0, 9.5), true, true);
        }
        c.DrawGeometry(null, Thin, Frozen(stand));
        c.DrawLine(Gap, new Point(-8.5, -8.5), new Point(8.5, 8.5));
        c.DrawLine(Thin, new Point(-8.5, -8.5), new Point(8.5, 8.5));
    }

    private static void Clipboard(DrawingContext c, bool cross)
    {
        c.DrawRoundedRectangle(null, Thin, new Rect(-7.8, -8.3, 15.6, 18.3), 3, 3);
        c.DrawRoundedRectangle(Ink, null, new Rect(-4.8, -11, 9.6, 5.6), 2, 2);
        c.DrawLine(Thin, cross ? new Point(-3, -1.4) : new Point(-3.4, .2), cross ? new Point(3, 4.6) : new Point(3.4, .2));
        c.DrawLine(Thin, cross ? new Point(3, -1.4) : new Point(-3.4, 4.8), cross ? new Point(-3, 4.6) : new Point(1, 4.8));
    }

    // A Material Symbol keeps its own margins, so it is scaled by its 960 grid and not by its shape.
    private static void Icon(DrawingContext c, Geometry symbol, double size)
    {
        double s = size / 960;
        c.PushTransform(new MatrixTransform(s, 0, 0, s, -size / 2, size / 2));
        c.DrawGeometry(Pink, null, symbol);
        c.Pop();
    }

    private static Geometry Smile(Rect r, double top, double bottom)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            void Corner(double x, double y, double radius) => g.ArcTo(new Point(x, y), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, true);
            g.BeginFigure(new Point(r.Left + top, r.Top), true, true);
            g.LineTo(new Point(r.Right - top, r.Top), true, true);
            Corner(r.Right, r.Top + top, top);
            g.LineTo(new Point(r.Right, r.Bottom - bottom), true, true);
            Corner(r.Right - bottom, r.Bottom, bottom);
            g.LineTo(new Point(r.Left + bottom, r.Bottom), true, true);
            Corner(r.Left, r.Bottom - bottom, bottom);
            g.LineTo(new Point(r.Left, r.Top + top), true, true);
            Corner(r.Left + top, r.Top, top);
        }
        return Frozen(shape);
    }

    private static Geometry Star(double x, double y, double r)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open())
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4, d = i % 2 == 1 ? r * .34 : r;
                var p = new Point(x + Math.Sin(a) * d, y - Math.Cos(a) * d);
                if (i == 0) g.BeginFigure(p, true, true);
                else g.LineTo(p, true, false);
            }
        return Frozen(shape);
    }

    private static Geometry Curve(Point from, Point control, Point to)
    {
        var shape = new StreamGeometry();
        using (var g = shape.Open()) { g.BeginFigure(from, false, false); g.QuadraticBezierTo(control, to, true, true); }
        return Frozen(shape);
    }

    private static Rect Centred(double w, double h) => new(-w / 2, -h / 2, w, h);
    private static double Mix(double a, double b, double t) => a + (b - a) * t;
    private static double Ease(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);
    private static double Spring(double t) { t = Math.Clamp(t, 0, 1) - 1; return 1 + 2.4 * t * t * t + 1.4 * t * t; }
    private static Pen Round(Brush brush, double width) => Frozen(new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }
}
