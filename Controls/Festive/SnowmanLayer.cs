using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls.Festive;

// Draws a SnowmanModel along the bottom of its element, which sits on the taskbar.
public sealed class SnowmanLayer : FrameworkElement
{
    private static readonly Brush Snow = Frozen(new RadialGradientBrush(new GradientStopCollection
    {
        new(Colors.White, 0), new(Color.FromRgb(0xF4, 0xF8, 0xFE), .6), new(Color.FromRgb(0xC9, 0xD8, 0xEE), 1)
    }) { Center = new Point(.42, .36), GradientOrigin = new Point(.36, .28), RadiusX = .68, RadiusY = .68 });
    private static readonly Pen SnowEdge = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(95, 60, 80, 120)), .8));
    private static readonly Pen Groove = Frozen(RoundPen(Color.FromArgb(120, 150, 175, 210), 1.1));
    private static readonly Brush Coal = Frozen(new SolidColorBrush(Color.FromRgb(0x22, 0x24, 0x2C)));
    private static readonly Brush Orange = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x86, 0x1F)));
    private static readonly Brush HatBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x2A, 0x2C, 0x38)));
    private static readonly Pen HatEdge = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(150, 150, 160, 190)), .7));
    private static readonly Brush Red = Frozen(new SolidColorBrush(Color.FromRgb(0xE0, 0x33, 0x3C)));
    private static readonly Pen RedPen = Frozen(RoundPen(Color.FromRgb(0xE0, 0x33, 0x3C), 3.6));
    private static readonly Pen RedTail = Frozen(RoundPen(Color.FromRgb(0xC2, 0x28, 0x31), 3.0));
    private static readonly Brush Yellow = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xC9, 0x1F)));
    private static readonly Pen YellowEdge = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xC2, 0x8E, 0x05)), .65));
    private static readonly Pen Twig = Frozen(RoundPen(Color.FromRgb(0x7A, 0x52, 0x30), 1.35));
    private static readonly Brush Wood = Frozen(new SolidColorBrush(Color.FromRgb(0xB9, 0x82, 0x4B)));
    private static readonly Pen WoodEdge = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x7A, 0x52, 0x30)), .65));
    private static readonly Geometry Dome = Frozen(Geometry.Parse("M -7.4,0 C -7.4,-7.8 7.4,-7.8 7.4,0 Z"));
    private static readonly Geometry Picket = Frozen(Geometry.Parse("M -1.9,1.5 L -1.9,-10 L 0,-13 L 1.9,-10 L 1.9,1.5 Z"));

    private FormattedText? _sign;

    public SnowmanModel? Model { get; set; }

    public SnowmanLayer() { IsHitTestVisible = false; }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
    private static Pen RoundPen(Color c, double w) => new(new SolidColorBrush(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    protected override void OnRender(DrawingContext dc)
    {
        var m = Model;
        if (m == null) return;
        // y = 0 at the taskbar from here on, up being negative.
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        dc.PushTransform(new TranslateTransform(0, ActualHeight));
        if (m.Phase is SnowmanPhase.Rolling or SnowmanPhase.Hopping) RollingBall(dc, m);
        if (m.Built > 0)
        {
            dc.PushTransform(new TranslateTransform(m.Site, -m.GroundHeight));
            if (m.Phase == SnowmanPhase.Melting) dc.PushTransform(new ScaleTransform(1 + .35 * m.Melted, Math.Max(.01, 1 - m.Melted)));
            Body(dc, m);
            if (m.Phase == SnowmanPhase.Melting) dc.Pop();
            dc.Pop();
        }
        foreach (var p in m.Pieces) DrawPiece(dc, p);
        dc.Pop(); dc.Pop();
    }

    private static void RollingBall(DrawingContext dc, SnowmanModel m)
    {
        dc.PushTransform(new TranslateTransform(m.BallX, -m.BallH));
        dc.DrawEllipse(Snow, SnowEdge, new Point(0, 0), m.BallR, m.BallR);
        // A curl of packed snow, so it's clearly rolling.
        dc.PushTransform(new RotateTransform(m.BallAngle * 180 / Math.PI));
        double r = m.BallR;
        dc.DrawLine(Groove, new Point(-r * .55, -r * .15), new Point(-r * .1, -r * .5));
        dc.DrawLine(Groove, new Point(r * .2, r * .5), new Point(r * .55, r * .2));
        dc.DrawLine(Groove, new Point(r * .1, -r * .15), new Point(r * .35, -r * .05));
        dc.Pop(); dc.Pop();
    }

    private void Body(DrawingContext dc, SnowmanModel m)
    {
        double lean = m.Lean * 180 / Math.PI;
        dc.PushTransform(new TranslateTransform(m.Tremble, 0));
        dc.PushTransform(new RotateTransform(lean * .35));
        Ball(dc, 0);
        dc.PushTransform(new RotateTransform(lean * .65, 0, -SnowmanModel.Centres[0]));
        if (m.Built > 1)
        {
            Arms(dc, m);
            Ball(dc, 1);
            double face = m.Pop(SnowmanGear.Face);
            if (face > 0)
                foreach (double y in new[] { 26.0, 30.5 }) dc.DrawEllipse(Coal, null, new Point(m.LookX * 1.4, -y), .95 * face, .95 * face);
        }
        if (m.Built > 2)
        {
            dc.PushTransform(new RotateTransform(lean * .5, 0, -35));
            Ball(dc, 2);
            Face(dc, m);
            Scarf(dc, m);
            if (m.Has(SnowmanGear.Hat)) Popped(dc, m, SnowmanGear.Hat, 0, -47.0, () => TopHat(dc));
            if (m.Has(SnowmanGear.HardHat) && !m.LostHardHat) Popped(dc, m, SnowmanGear.HardHat, 0, -46.2, () => HardHat(dc));
            dc.Pop();
        }
        dc.Pop(); dc.Pop(); dc.Pop();
        if (m.Has(SnowmanGear.Fence)) Fence(dc, m);
        if (m.Has(SnowmanGear.Sign)) Popped(dc, m, SnowmanGear.Sign, 35, 0, () => Sign(dc));
    }

    private static void Popped(DrawingContext dc, SnowmanModel m, SnowmanGear g, double x, double y, Action draw)
    {
        double s = m.Pop(g);
        if (s <= 0) return;
        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new ScaleTransform(s, s));
        draw();
        dc.Pop(); dc.Pop();
    }

    private static void Ball(DrawingContext dc, int i) =>
        dc.DrawEllipse(Snow, SnowEdge, new Point(0, -SnowmanModel.Centres[i]), SnowmanModel.Radii[i], SnowmanModel.Radii[i] * (i == 0 ? .95 : 1));

    private static void Arms(DrawingContext dc, SnowmanModel m)
    {
        double s = m.Pop(SnowmanGear.Arms), up = m.Worry * 10;
        if (s <= 0) return;
        foreach (int side in new[] { -1, 1 })
        {
            var from = new Point(side * 7.8, -30);
            var hand = new Point(side * (7.8 + 12.5 * s), -(30 + (5.5 + up) * s));
            dc.DrawLine(Twig, from, hand);
            dc.DrawLine(Twig, hand, new Point(hand.X + side * 3 * s, hand.Y - 3.2 * s));
            dc.DrawLine(Twig, hand, new Point(hand.X + side * 3.6 * s, hand.Y + .4 * s));
        }
    }

    private static void Face(DrawingContext dc, SnowmanModel m)
    {
        double s = m.Pop(SnowmanGear.Face), cy = -SnowmanModel.Centres[2], lx = m.LookX * 1.4, ly = -m.LookH * 1.1;
        if (s <= 0) return;
        double r = (.95 + .45 * m.Worry) * s;
        foreach (int side in new[] { -1, 1 })
            dc.DrawEllipse(Coal, null, new Point(side * 2.5 + lx, cy - 1.4 + ly), r, m.Blinking ? .3 : r);
        if (m.Worry > .3) dc.DrawEllipse(Coal, null, new Point(lx * .8, cy + 3.6 + ly * .5), 1.2, 1.5);
        else
            for (int k = -2; k <= 2; k++)
                dc.DrawEllipse(Coal, null, new Point(k * 1.35 + lx * .8, cy + 3.8 - k * k * .32 + ly * .5), .5 * s, .5 * s);

        double c = m.Pop(SnowmanGear.Carrot);
        if (c <= 0) return;
        double point = Math.Abs(m.LookX) < .25 ? .7 : Math.Sign(m.LookX) * Math.Max(.6, Math.Abs(m.LookX));
        Carrot(dc, new Point(lx, cy + .7 + ly), point * 7.2 * c, 1.35 * c);
    }

    private static void Carrot(DrawingContext dc, Point at, double length, double half)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(at.X, at.Y - half), true, true);
            ctx.LineTo(new Point(at.X + length, at.Y + .8), false, true);
            ctx.LineTo(new Point(at.X, at.Y + half), false, true);
        }
        geo.Freeze();
        dc.DrawGeometry(Orange, null, geo);
        dc.DrawEllipse(Orange, null, at, half, half);
    }

    private static void Scarf(DrawingContext dc, SnowmanModel m)
    {
        double s = m.Pop(SnowmanGear.Scarf);
        if (s <= 0) return;
        dc.DrawLine(RedTail, new Point(3.5, -34.5), new Point(3.5 + 2.8 * s, -34.5 + 9.5 * s));
        dc.DrawLine(RedPen, new Point(-6.0 * s, -34.5), new Point(6.0 * s, -34.5));
    }

    private static void TopHat(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(HatBrush, HatEdge, new Rect(-4.8, -9.2, 9.6, 10), 1.0, 1.0);
        dc.DrawRectangle(Red, null, new Rect(-4.8, -2.6, 9.6, 2.0));
        dc.DrawRoundedRectangle(HatBrush, HatEdge, new Rect(-7.8, -.8, 15.6, 2.0), 1.0, 1.0);
    }

    private static void HardHat(DrawingContext dc)
    {
        dc.DrawGeometry(Yellow, YellowEdge, Dome);
        dc.DrawRoundedRectangle(Yellow, YellowEdge, new Rect(-1.4, -6.8, 2.8, 6.4), 1.1, 1.1);
        dc.DrawRoundedRectangle(Yellow, YellowEdge, new Rect(-9.2, -.9, 18.4, 2.0), 1.0, 1.0);
    }

    private static void Fence(DrawingContext dc, SnowmanModel m)
    {
        double s = m.Pop(SnowmanGear.Fence);
        for (int k = -3; k <= 3; k++)
        {
            dc.PushTransform(new TranslateTransform(k * 7.8, m.GroundHeight * .5));
            dc.PushTransform(new ScaleTransform(1, Math.Max(.01, s)));
            dc.DrawGeometry(Wood, WoodEdge, Picket);
            dc.Pop(); dc.Pop();
        }
        dc.DrawRectangle(Wood, WoodEdge, new Rect(-27, -7 * s + m.GroundHeight * .5, 54, 1.8));
    }

    private void Sign(DrawingContext dc)
    {
        _sign ??= new FormattedText("NO MICE", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), 6, Coal, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawRectangle(Wood, WoodEdge, new Rect(-1.2, -18, 2.4, 21));
        dc.PushTransform(new RotateTransform(-4));
        dc.DrawRoundedRectangle(Wood, WoodEdge, new Rect(-15.5, -27, 31, 10.5), 1.6, 1.6);
        dc.DrawText(_sign, new Point(-_sign.Width / 2, -21.8 - _sign.Height / 2));
        dc.Pop();
    }

    private void DrawPiece(DrawingContext dc, SnowmanModel.Piece p)
    {
        dc.PushOpacity(Math.Clamp(p.Life / .6, 0, 1));
        dc.PushTransform(new TranslateTransform(p.X, -p.H));
        if (p.Kind != SnowmanModel.PieceKind.Grain) dc.PushTransform(new RotateTransform(p.Angle * 180 / Math.PI));
        switch (p.Kind)
        {
            case SnowmanModel.PieceKind.Grain: dc.DrawEllipse(Snow, null, new Point(0, 0), p.R, p.R); break;
            case SnowmanModel.PieceKind.Ball: dc.DrawEllipse(Snow, SnowEdge, new Point(0, 0), p.R, p.R); break;
            case SnowmanModel.PieceKind.Head:
                dc.DrawEllipse(Snow, SnowEdge, new Point(0, 0), p.R, p.R);
                foreach (int side in new[] { -1, 1 }) dc.DrawEllipse(Coal, null, new Point(side * 2.5, -1.4), 1.3, 1.3);
                dc.DrawEllipse(Coal, null, new Point(0, 3.3), 1.3, 1.7);
                break;
            case SnowmanModel.PieceKind.Hat: TopHat(dc); break;
            case SnowmanModel.PieceKind.HardHat: HardHat(dc); break;
            case SnowmanModel.PieceKind.Carrot: Carrot(dc, new Point(-3, 0), 7.2, 1.35); break;
            case SnowmanModel.PieceKind.Stick: dc.DrawLine(Twig, new Point(-6.5, 0), new Point(6.5, 0)); break;
            case SnowmanModel.PieceKind.Scarf: dc.DrawLine(RedPen, new Point(-5.5, 0), new Point(5.5, 0)); break;
            case SnowmanModel.PieceKind.Plank: dc.DrawRectangle(Wood, WoodEdge, new Rect(-1.8, -6, 3.6, 12)); break;
            case SnowmanModel.PieceKind.Sign: dc.PushTransform(new TranslateTransform(0, 14)); Sign(dc); dc.Pop(); break;
        }
        if (p.Kind != SnowmanModel.PieceKind.Grain) dc.Pop();
        dc.Pop(); dc.Pop();
    }
}
