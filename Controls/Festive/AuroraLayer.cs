using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace AgyPet.Controls.Festive;

// Renders AuroraModel using half-resolution radial Gaussian plumes with two-pass GPU BlurEffect
// for silky, strip-free northern lights along the top of the screen.
public sealed class AuroraLayer : Grid
{
    private readonly struct RibbonSpec
    {
        public readonly double YBase, Amp, Freq1, Freq2, Speed, Height, Alpha;
        public readonly int BrushSet;
        public RibbonSpec(double yBase, double amp, double f1, double f2, double spd, double h, double a, int bs)
        {
            YBase = yBase; Amp = amp; Freq1 = f1; Freq2 = f2; Speed = spd; Height = h; Alpha = a; BrushSet = bs;
        }
    }

    private static readonly RibbonSpec[] Ribbons =
    {
        new(5.5, 4.5, 2.3, 5.1,  0.24, 28, 0.40, 0),
        new(10.5, 5.5, 3.1, 6.4, -0.19, 32, 0.32, 1)
    };

    private static readonly Brush[] PlumeBrushes =
    {
        MakeRadialPlume(Color.FromRgb(48, 232, 136), Color.FromRgb(18, 128, 82)),
        MakeRadialPlume(Color.FromRgb(88, 248, 172), Color.FromRgb(24, 156, 114)),
        MakeRadialPlume(Color.FromRgb(230, 198, 92), Color.FromRgb(32, 148, 96))
    };

    private sealed class PlumePass : FrameworkElement
    {
        private readonly AuroraLayer _owner;
        private readonly double _alphaScale;
        public PlumePass(AuroraLayer owner, double alphaScale, double blurRadius)
        {
            _owner = owner;
            _alphaScale = alphaScale;
            IsHitTestVisible = false;
            RenderTransform = new ScaleTransform(2, 2);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
            Effect = new BlurEffect { Radius = blurRadius, RenderingBias = RenderingBias.Performance };
        }
        protected override void OnRender(DrawingContext dc) => _owner.DrawPlumes(dc, _alphaScale);
    }

    private readonly PlumePass _widePass, _rayPass;
    public AuroraModel? Model { get; set; }

    public AuroraLayer()
    {
        IsHitTestVisible = false;
        _widePass = new PlumePass(this, 0.85, 14.0);
        _rayPass = new PlumePass(this, 0.60, 6.5);
        Children.Add(_widePass);
        Children.Add(_rayPass);
    }

    private static Brush MakeRadialPlume(Color core, Color edge)
    {
        var g = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.62),
            GradientOrigin = new Point(0.5, 0.62),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(255, core.R, core.G, core.B), 0.0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(145, edge.R, edge.G, edge.B), 0.52));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, edge.R, edge.G, edge.B), 1.0));
        g.Freeze();
        return g;
    }

    public void Refresh()
    {
        _widePass.InvalidateVisual();
        _rayPass.InvalidateVisual();
    }

    private void DrawPlumes(DrawingContext dc, double alphaScale)
    {
        var m = Model;
        if (m == null || m.IsGone || m.Width < 100) return;

        double bw = m.Width * 0.5;
        double bh = AuroraModel.StripHeight * 0.5;
        double time = m.Time;

        dc.PushOpacity(m.Opacity * alphaScale);

        foreach (var r in Ribbons)
        {
            const int steps = 110;
            double prevX = -999;
            for (int i = 0; i <= steps; i++)
            {
                double u = i / (double)steps;
                double fold = Math.Sin(u * 6.8 + time * r.Speed) * 0.042 + Math.Sin(u * 13.5 - time * r.Speed * 1.4) * 0.018;
                double x = (u + fold) * bw;
                double y = r.YBase + Math.Sin(u * r.Freq1 * Math.PI + time * r.Speed * 1.5) * r.Amp
                                   + Math.Cos(u * r.Freq2 * Math.PI - time * r.Speed * 0.9) * (r.Amp * 0.45);

                double dx = prevX < -500 ? (bw / steps) : Math.Abs(x - prevX);
                prevX = x;
                double density = Math.Min(2.2, (bw / steps) / Math.Max(0.45, dx));
                double shimmer = 0.62 + 0.38 * Math.Sin(u * 19 + time * 1.1 + r.YBase) * Math.Cos(u * 11 - time * 0.75);
                double edgeFade = Math.Sin(Math.Clamp(u, 0, 1) * Math.PI);

                double screenX = (x / bw) * m.Width;
                double pDim = m.PointerX is double px
                    ? Math.Clamp((Math.Abs(px - screenX) - 45) / 85.0, 0.16, 1.0)
                    : 1.0;

                double a = Math.Min(0.85, r.Alpha * density * shimmer * (0.35 + 0.65 * edgeFade) * pDim);
                if (a < 0.02) continue;

                double ry = Math.Min(bh * 0.42, r.Height * (0.40 + 0.22 * shimmer));
                double rx = 12.0 + 5.0 * shimmer;
                double cy = Math.Clamp(y, 2.0, bh - ry);

                var brush = density > 1.28 ? PlumeBrushes[2] : PlumeBrushes[r.BrushSet];
                dc.PushOpacity(a);
                dc.DrawEllipse(brush, null, new Point(x, cy), rx, ry);
                dc.Pop();
            }
        }

        dc.Pop();
    }
}
