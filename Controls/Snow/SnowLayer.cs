using System;
using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls.Snow;

// Draws a SnowSimulation: the taskbar drift and the pod's pile as one polygon each, flakes and loose snow as dots.
public sealed class SnowLayer : FrameworkElement
{
    private static readonly Brush FlakeBrush = Frozen(new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)));
    private static readonly Brush GrainBrush = Frozen(new SolidColorBrush(Colors.White));
    // A faint blue-grey edge so the pile still reads on a white window or a light wallpaper.
    private static readonly Pen EdgePen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(70, 60, 80, 120)), .75));
    private static readonly Pen GlintPen = Frozen(new Pen(Brushes.White, .6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

    private Brush? _pileBrush;
    private double _pileBrushTop = double.NaN;
    private Brush? _groundBrush;
    private double _groundBrushHeight = double.NaN;

    public SnowSimulation? Simulation { get; set; }

    public SnowLayer()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = false;
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private static Brush SnowGradient(double top, double bottom)
    {
        var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, top), EndPoint = new Point(0, bottom) };
        b.GradientStops.Add(new GradientStop(Colors.White, 0));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xF1, 0xF5, 0xFB), .7));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xCB, 0xD8, 0xEC), 1));
        b.Freeze();
        return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var sim = Simulation;
        if (sim == null || sim.Width <= 1) return;
        DrawGround(dc, sim);
        DrawPile(dc, sim);
        foreach (var f in sim.Flakes)
        {
            double r = f.Size / 2;
            dc.DrawEllipse(FlakeBrush, null, new Point(f.X, f.Y), r, r);
        }
        foreach (var g in sim.Grains)
        {
            double r = g.Size / 2;
            dc.DrawEllipse(GrainBrush, null, new Point(g.X, g.Y), r, r);
        }
        foreach (var gl in sim.Glints)
        {
            double k = Math.Sin(Math.PI * gl.T / gl.Life), r = 2.2 * k;
            if (k <= 0) continue;
            dc.PushOpacity(k);
            dc.DrawLine(GlintPen, new Point(gl.X - r, gl.Y), new Point(gl.X + r, gl.Y));
            dc.DrawLine(GlintPen, new Point(gl.X, gl.Y - r), new Point(gl.X, gl.Y + r));
            dc.Pop();
        }
    }

    private void DrawPile(DrawingContext dc, SnowSimulation sim)
    {
        if (sim.Support is not (int a, int b)) return;
        var h = sim.Pile; var fl = sim.Floor;
        bool any = false;
        for (int x = a; x < b; x++) if (h[x] > .05) { any = true; break; }
        if (!any) return;

        // A 5-tap blur keeps the surface soft without changing the simulation.
        float H(int x) => h[Math.Clamp(x, a, b - 1)];
        double Smooth(int x) => (H(x - 2) + 2 * H(x - 1) + 3 * h[x] + 2 * H(x + 1) + H(x + 2)) / 9.0;

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(a, fl[a]), true, true);
            var pts = new Point[(b - a) * 2 + 1];
            int n = 0;
            for (int x = a; x < b; x++) pts[n++] = new Point(x + .5, fl[x] - Smooth(x));
            pts[n++] = new Point(b, fl[b - 1]);
            for (int x = b - 1; x >= a; x--) pts[n++] = new Point(x + .5, fl[x]);
            ctx.PolyLineTo(pts, false, false);
        }
        geo.Freeze();
        if (_pileBrush == null || _pileBrushTop != sim.SurfaceTop)
        {
            _pileBrushTop = sim.SurfaceTop;
            _pileBrush = SnowGradient(sim.SurfaceTop - sim.Cap - 2, sim.SurfaceTop + 2);
        }
        dc.DrawGeometry(_pileBrush, null, geo);

        // Edge only where there's snow, so bare parts of the shell get no outline.
        var edge = new StreamGeometry();
        using (var ctx = edge.Open())
        {
            bool open = false;
            for (int x = a; x < b; x++)
            {
                double s = Smooth(x);
                var p = new Point(x + .5, fl[x] - s);
                if (s > .3) { if (!open) { ctx.BeginFigure(p, false, false); open = true; } else ctx.LineTo(p, true, false); }
                else open = false;
            }
        }
        edge.Freeze();
        dc.DrawGeometry(null, EdgePen, edge);
    }

    private void DrawGround(DrawingContext dc, SnowSimulation sim)
    {
        var g = sim.Ground;
        bool any = false;
        foreach (float v in g) if (v > .05) { any = true; break; }
        if (!any) return;
        double baseY = sim.Height, cell = SnowSimulation.GroundCell;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, baseY), true, true);
            var pts = new Point[g.Length + 1];
            for (int i = 0; i < g.Length; i++)
            {
                double s = (g[Math.Max(0, i - 1)] + 2 * g[i] + g[Math.Min(g.Length - 1, i + 1)]) / 4.0;
                pts[i] = new Point(i * cell + cell / 2, baseY - s);
            }
            pts[g.Length] = new Point(sim.Width, baseY);
            ctx.PolyLineTo(pts, true, false);
        }
        geo.Freeze();
        if (_groundBrush == null || _groundBrushHeight != baseY)
        {
            _groundBrushHeight = baseY;
            _groundBrush = SnowGradient(baseY - SnowSimulation.GroundMax, baseY);
        }
        dc.DrawGeometry(_groundBrush, null, geo);
    }
}
