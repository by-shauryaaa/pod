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

    private static readonly Pen CrystalPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(240, 255, 255, 255)), .85) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    private static readonly Brush DropBrush = Frozen(new SolidColorBrush(Color.FromArgb(215, 205, 228, 250)));
    private static readonly Brush IceBrush = Frozen(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(245, 244, 249, 255), 0),
        new(Color.FromArgb(205, 190, 216, 244), .55),
        new(Color.FromArgb(225, 236, 246, 255), 1)
    }, 90));
    private static readonly Pen IceShine = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), .6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

    private Brush? _pileBrush;
    private double _pileBrushTop = double.NaN;
    private Brush? _groundBrush;
    private double _groundBrushHeight = double.NaN;

    public SnowSimulation? Simulation { get; set; }
    // Ultra Festive: the bigger flakes are six-armed snowflakes.
    public bool Crystals { get; set; }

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
        foreach (var s in sim.Shards) DrawIcicle(dc, s.X, s.Y, s.Len, s.W, s.Angle);
        DrawGround(dc, sim);
        DrawPile(dc, sim);
        DrawIcicles(dc, sim);
        foreach (var f in sim.Flakes)
        {
            double r = f.Size / 2;
            if (Crystals && f.Size > 2.6) { DrawCrystal(dc, f); continue; }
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

    private static void DrawCrystal(DrawingContext dc, SnowSimulation.Flake f)
    {
        double r = f.Size * 1.75, turn = f.Phase + f.Y * .012 * (f.Drift < 0 ? -1 : 1);
        for (int k = 0; k < 6; k++)
        {
            double a = turn + k * Math.PI / 3, cx = Math.Cos(a), sy = Math.Sin(a);
            dc.DrawLine(CrystalPen, new Point(f.X, f.Y), new Point(f.X + cx * r, f.Y + sy * r));
            // A pair of barbs two thirds of the way out.
            var fork = new Point(f.X + cx * r * .58, f.Y + sy * r * .58);
            foreach (double b in new[] { a - .8, a + .8 })
                dc.DrawLine(CrystalPen, fork, new Point(fork.X + Math.Cos(b) * r * .34, fork.Y + Math.Sin(b) * r * .34));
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

    private static void DrawIcicles(DrawingContext dc, SnowSimulation sim)
    {
        foreach (var i in sim.Icicles)
        {
            if (i.Len <= .3) continue;
            var (x, y) = sim.IcicleRoot(i);
            DrawIcicle(dc, x, y, i.Len, i.W * Math.Clamp(i.Len / i.Max + .35, 0, 1), 0);
            // A drop swells at the tip for a second before it falls.
            if (i.Len > 4 && i.Drip < 1)
            {
                double r = 1.2 * (1 - Math.Max(0, i.Drip));
                dc.DrawEllipse(DropBrush, null, new Point(x, y + i.Len + r * .4), r, r * 1.15);
            }
        }
        foreach (var d in sim.Drops) dc.DrawEllipse(DropBrush, null, new Point(d.X, d.Y), d.Size * .42, d.Size * (d.Vy > 200 ? .8 : .45));
    }

    // Hanging from (x, y): a flared root, then a taper to a point.
    private static void DrawIcicle(DrawingContext dc, double x, double y, double len, double w, double angle)
    {
        const int steps = 7;
        double Half(double t) => w / 2 * Math.Pow(1 - t, 1.15) * (1 + .07 * Math.Sin(t * 13 + x)) + w * .45 * Math.Exp(-t * len / 1.1);
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(x - Half(0), y), true, true);
            for (int k = 1; k <= steps; k++) ctx.LineTo(new Point(x - Half(k / (double)steps), y + len * k / steps), true, true);
            for (int k = steps; k >= 0; k--) ctx.LineTo(new Point(x + Half(k / (double)steps), y + len * k / steps), true, true);
        }
        geo.Freeze();
        if (angle != 0) dc.PushTransform(new RotateTransform(angle * 180 / Math.PI, x, y + len));
        dc.DrawGeometry(IceBrush, EdgePen, geo);
        if (len > 4) dc.DrawLine(IceShine, new Point(x - w * .16, y + len * .12), new Point(x - w * .07, y + len * .62));
        if (angle != 0) dc.Pop();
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
            // Level with its end cells at the edges of the screen, so the drift runs off them.
            var pts = new Point[g.Length + 3];
            pts[0] = new Point(0, baseY - GroundHeight(g, 0));
            for (int i = 0; i < g.Length; i++)
                pts[i + 1] = new Point(i * cell + cell / 2, baseY - GroundHeight(g, i));
            pts[g.Length + 1] = new Point(sim.Width, baseY - GroundHeight(g, g.Length - 1));
            pts[g.Length + 2] = new Point(sim.Width, baseY);
            ctx.PolyLineTo(pts, true, false);
        }
        geo.Freeze();
        if (_groundBrush == null || _groundBrushHeight != baseY)
        {
            _groundBrushHeight = baseY;
            _groundBrush = SnowGradient(baseY - SnowSimulation.GroundMax, baseY);
        }
        dc.DrawGeometry(_groundBrush, null, geo);

        // The same faint edge as the pile, only where there's snow.
        var edge = new StreamGeometry();
        using (var ctx = edge.Open())
        {
            bool open = false;
            for (int i = 0; i < g.Length; i++)
            {
                double s = GroundHeight(g, i);
                var p = new Point(i * cell + cell / 2, baseY - s);
                if (s > .4) { if (!open) { ctx.BeginFigure(p, false, false); open = true; } else ctx.LineTo(p, true, true); }
                else open = false;
            }
        }
        edge.Freeze();
        dc.DrawGeometry(null, EdgePen, edge);
    }

    private static double GroundHeight(float[] g, int i) => (g[Math.Max(0, i - 1)] + 2 * g[i] + g[Math.Min(g.Length - 1, i + 1)]) / 4.0;
}
