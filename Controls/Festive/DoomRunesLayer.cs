using System;
using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls.Festive;

// Rotating concentric Doctor Doom circular runes behind both rounded ends of the pod shell.
public sealed class DoomRunesLayer : FrameworkElement
{
    private const double Radius = 28.5;
    public const double StripHeight = PodVisualSpec.ShellHeight + 16;

    private static readonly Brush HaloBrush = Frozen(new RadialGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(62, 54, 236, 136), 0.35),
        new(Color.FromArgb(0, 54, 236, 136), 1.0)
    }));

    private static readonly Pen EmeraldPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x36, 0xEC, 0x88)), 1.05));
    private static readonly Pen GoldPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0xE6, 0xBE, 0x58)), 0.95));
    private static readonly Geometry OuterRings = BuildOuterRings();
    private static readonly Geometry SealSquares = BuildSealSquares();

    private double _angle, _opacity, _hoverDim = 1;
    private double _shellLeft, _shellWidth;

    public DoomRunesLayer()
    {
        IsHitTestVisible = false;
        Height = StripHeight;
        Visibility = Visibility.Collapsed;
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private static Geometry BuildOuterRings()
    {
        var g = new GeometryGroup();
        g.Children.Add(new EllipseGeometry(new Point(0, 0), Radius, Radius));
        g.Children.Add(new EllipseGeometry(new Point(0, 0), Radius * 0.78, Radius * 0.78));
        for (int i = 0; i < 12; i++)
        {
            double a = i * Math.PI * 2 / 12;
            double c = Math.Cos(a), s = Math.Sin(a);
            g.Children.Add(new LineGeometry(
                new Point(c * Radius * 0.81, s * Radius * 0.81),
                new Point(c * Radius * 0.98, s * Radius * 0.98)));
        }
        g.Freeze();
        return g;
    }

    private static Geometry BuildSealSquares()
    {
        var g = new GeometryGroup();
        double r = Radius * 0.78;
        for (int sq = 0; sq < 2; sq++)
        {
            double rot = sq * Math.PI / 4;
            var fig = new PathFigure { IsClosed = true };
            for (int i = 0; i < 4; i++)
            {
                double a = rot + i * Math.PI / 2;
                var pt = new Point(Math.Cos(a) * r, Math.Sin(a) * r);
                if (i == 0) fig.StartPoint = pt;
                else fig.Segments.Add(new LineSegment(pt, true));
            }
            var pg = new PathGeometry();
            pg.Figures.Add(fig);
            g.Children.Add(pg);
        }
        g.Freeze();
        return g;
    }

    public bool Update(double dt, bool wanted, double shellLeft, double shellWidth, bool pointerNear, bool calm)
    {
        double nextOp = Math.Clamp(_opacity + (wanted ? dt / 0.7 : -dt / 0.5), 0, 1);
        double targetHover = pointerNear ? 0.34 : 0.88;
        double nextHover = _hoverDim + (targetHover - _hoverDim) * Math.Min(1, dt * 8);

        bool changed = Math.Abs(nextOp - _opacity) > 0.001 || Math.Abs(nextHover - _hoverDim) > 0.005
            || Math.Abs(shellLeft - _shellLeft) > 0.1 || Math.Abs(shellWidth - _shellWidth) > 0.1;

        _opacity = nextOp;
        _hoverDim = nextHover;
        _shellLeft = shellLeft;
        _shellWidth = shellWidth;
        Width = Math.Max(1, shellLeft + shellWidth + Radius + 8);

        if (_opacity <= 0.001 || shellWidth <= 10)
        {
            if (Visibility != Visibility.Collapsed) Visibility = Visibility.Collapsed;
            return changed;
        }

        if (Visibility != Visibility.Visible) Visibility = Visibility.Visible;
        if (!calm)
        {
            _angle = (_angle + dt * 0.45) % (Math.PI * 2);
            changed = true;
        }
        if (changed) InvalidateVisual();
        return changed;
    }

    public void Clear()
    {
        _opacity = 0;
        if (Visibility != Visibility.Collapsed) Visibility = Visibility.Collapsed;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_opacity <= 0.001 || _shellWidth <= 10) return;

        double r = PodVisualSpec.ShellHeight / 2.0;
        double cy = StripHeight / 2.0;
        double leftX = _shellLeft + r - 2.5;
        double rightX = _shellLeft + _shellWidth - r + 2.5;
        double deg = _angle * 180 / Math.PI;

        dc.PushOpacity(_opacity * _hoverDim);
        DrawRune(dc, leftX, cy, deg, goldSeal: false);
        if (_shellWidth > PodVisualSpec.ShellHeight + 2)
            DrawRune(dc, rightX, cy, -deg, goldSeal: true);
        dc.Pop();
    }

    private static void DrawRune(DrawingContext dc, double cx, double cy, double angleDeg, bool goldSeal)
    {
        dc.PushTransform(new TranslateTransform(cx, cy));
        dc.PushTransform(new RotateTransform(angleDeg));
        dc.DrawEllipse(HaloBrush, null, new Point(0, 0), Radius * 1.3, Radius * 1.3);
        dc.DrawGeometry(null, EmeraldPen, OuterRings);
        dc.DrawGeometry(null, goldSeal ? GoldPen : EmeraldPen, SealSquares);
        dc.Pop();
        dc.Pop();
    }
}
