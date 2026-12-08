using System;
using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls.Festive;

// Draws rare small 3D-shaded Christmas trees, landed 3D gifts, and cursor-hover sparkle bursts along the taskbar strip.
public sealed class TaskbarFestiveLayer : FrameworkElement
{
    private static readonly Brush ShadowBrush = Frozen(new SolidColorBrush(Color.FromArgb(42, 10, 20, 40)));
    private static readonly Brush TrunkBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x63, 0x3D, 0x22)));
    private static readonly Brush StarBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x4A)));
    private static readonly Brush StarGlow = Frozen(new RadialGradientBrush(Color.FromArgb(145, 255, 220, 90), Color.FromArgb(0, 255, 220, 90)));
    private static readonly Brush SnowCap = Frozen(new LinearGradientBrush(
        Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xD5, 0xE3, 0xF5), 0));

    private static readonly Brush[] TierBrushes =
    {
        Frozen(PineBrush(Color.FromRgb(0x2F, 0x86, 0x4D), Color.FromRgb(0x1E, 0x62, 0x37), Color.FromRgb(0x12, 0x3F, 0x22))),
        Frozen(PineBrush(Color.FromRgb(0x36, 0x95, 0x56), Color.FromRgb(0x23, 0x6E, 0x3E), Color.FromRgb(0x15, 0x48, 0x28))),
        Frozen(PineBrush(Color.FromRgb(0x3E, 0xA4, 0x60), Color.FromRgb(0x28, 0x7A, 0x46), Color.FromRgb(0x18, 0x50, 0x2D)))
    };

    private static readonly Brush[] LightBrushes =
    {
        Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0xDC, 0x5A))),
        Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x5A, 0x5A))),
        Frozen(new SolidColorBrush(Color.FromRgb(0x6C, 0xE6, 0x8D))),
        Frozen(new SolidColorBrush(Color.FromRgb(0x6E, 0xBA, 0xFF)))
    };

    public TaskbarFestiveModel? Model { get; set; }
    public bool Calm { get; set; }

    public TaskbarFestiveLayer() { IsHitTestVisible = false; }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private static Brush PineBrush(Color left, Color mid, Color right)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0.3), EndPoint = new Point(1, 0.7) };
        b.GradientStops.Add(new GradientStop(left, 0));
        b.GradientStops.Add(new GradientStop(mid, 0.55));
        b.GradientStops.Add(new GradientStop(right, 1));
        return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var m = Model;
        if (m == null) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        dc.PushTransform(new TranslateTransform(0, ActualHeight));

        foreach (var t in m.Trees) DrawTree(dc, m, t);
        foreach (var g in m.Gifts) DrawLandedGift(dc, g);
        foreach (var s in m.Sparkles)
            Gift3DRenderer.DrawSparkle(dc, s.X, -s.H, s.Size, s.Colour, s.Life / s.MaxLife, s.FourPoint);

        dc.Pop();
        dc.Pop();
    }

    private void DrawTree(DrawingContext dc, TaskbarFestiveModel m, TaskbarFestiveModel.PineTree t)
    {
        if (t.Grow <= 0.01) return;
        double ground = m.GroundAt(t.X);
        double scale = EaseOut(t.Grow);
        double h = t.Height * scale, w = t.Width * scale;

        dc.PushTransform(new TranslateTransform(t.X, -ground + 1.2));
        dc.PushTransform(new RotateTransform(t.Sway * 180 / Math.PI));

        // Soft shadow on the snow drift
        dc.DrawEllipse(ShadowBrush, null, new Point(0, 0), w * 0.44, 1.8);

        // Small wooden trunk
        double trunkH = h * 0.17, trunkW = Math.Max(2.2, w * 0.19);
        dc.DrawRoundedRectangle(TrunkBrush, null, new Rect(-trunkW / 2, -trunkH, trunkW, trunkH + 0.8), 0.6, 0.6);

        // 3 overlapping 3D-shaded evergreen cones with snow-dusted upper tips
        var tiers = new (double Y0, double Y1, double R, int BrushIdx)[]
        {
            (trunkH * 0.8, h * 0.52, w * 0.52, 0),
            (h * 0.36, h * 0.75, w * 0.40, 1),
            (h * 0.60, h * 0.96, w * 0.28, 2),
        };
        foreach (var (y0, y1, r, bi) in tiers)
        {
            var cone = new StreamGeometry();
            using (var ctx = cone.Open())
            {
                ctx.BeginFigure(new Point(0, -y1), true, true);
                ctx.LineTo(new Point(-r, -y0), true, false);
                ctx.QuadraticBezierTo(new Point(0, -y0 + 1.6), new Point(r, -y0), true, false);
            }
            cone.Freeze();
            dc.DrawGeometry(TierBrushes[bi], null, cone);

            // Snow cap dusting the top half of each bough cone
            double sy0 = y1 - (y1 - y0) * 0.38;
            double sr = r * 0.36;
            var cap = new StreamGeometry();
            using (var ctx = cap.Open())
            {
                ctx.BeginFigure(new Point(0, -y1 - 0.3), true, true);
                ctx.LineTo(new Point(-sr, -sy0), true, false);
                ctx.QuadraticBezierTo(new Point(0, -sy0 + 1.1), new Point(sr, -sy0), true, false);
            }
            cap.Freeze();
            dc.DrawGeometry(SnowCap, null, cap);
        }

        // Tiny golden star topper
        double starY = -h * 0.98;
        dc.DrawEllipse(StarGlow, null, new Point(0, starY), 3.2, 3.2);
        dc.DrawEllipse(StarBrush, null, new Point(0, starY), 1.35, 1.35);

        // 4 subtle fairy light dots
        if (scale > 0.5)
        {
            for (int i = 0; i < 4; i++)
            {
                double ly = -(h * (0.28 + i * 0.16));
                double lx = Math.Sin(i * 2.3 + t.Phase) * (w * (0.28 - i * 0.05));
                double tw = Calm ? 0.85 : 0.45 + 0.55 * Math.Sin(m.Time * 3.4 + i * 1.9 + t.Phase);
                dc.PushOpacity(tw * scale);
                dc.DrawEllipse(LightBrushes[i % LightBrushes.Length], null, new Point(lx, ly), 1.05, 1.05);
                dc.Pop();
            }
        }

        dc.Pop();
        dc.Pop();
    }

    private static void DrawLandedGift(DrawingContext dc, TaskbarFestiveModel.LandedGift g)
    {
        double fade = g.Age > g.MaxAge - 1.5 ? Math.Clamp((g.MaxAge - g.Age) / 1.5, 0, 1) : 1;
        double cy = -g.H - g.Size * 0.38;
        dc.DrawEllipse(ShadowBrush, null, new Point(g.X, -g.H + 0.8), g.Size * 0.55, 1.8);
        Gift3DRenderer.DrawGift3D(dc, g.X, cy, g.Size, 0.22, g.Yaw, g.Tilt, g.Colour, fade);
    }

    private static double EaseOut(double t) => 1 - Math.Pow(1 - Math.Clamp(t, 0, 1), 3);
}
