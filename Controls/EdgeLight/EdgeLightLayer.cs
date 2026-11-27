using System;
using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls.EdgeLight;

// Draws the edge light: a soft band around the element's edges with rounded, concentric corners
// (docs/edge-light-plan.md). Straight edges are linear gradients and corners are radial gradients with the same
// profile, so the band is smooth all the way round without a blur effect.
public sealed class EdgeLightLayer : FrameworkElement
{
    // Brightness across the band, from the screen edge (0) inwards (1): a soft rise, a bright core, a long fall.
    public static readonly (double Offset, double Alpha)[] Profile =
    {
        (0.00, 0.00), (0.05, 0.45), (0.13, 0.92), (0.20, 1.00), (0.58, 1.00),
        (0.70, 0.70), (0.82, 0.30), (0.92, 0.08), (1.00, 0.00)
    };

    // The inner corner's radius as a share of the band.
    public const double InnerRadiusFactor = .9;

    private Color _color = Colors.White;
    private double _band = 90;

    public EdgeLightLayer()
    {
        IsHitTestVisible = false;
        // Edges and corners meet on DIP lines; aliased clips tile without hairline seams. The visible
        // outer edge of every piece has zero alpha, so nothing looks jagged.
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
    }

    public Color LightColor
    {
        get => _color;
        set { if (_color != value) { _color = value; InvalidateVisual(); } }
    }

    public double Band
    {
        get => _band;
        set { if (Math.Abs(_band - value) > .01) { _band = value; InvalidateVisual(); } }
    }

    // The outer corner radius for a band in an area, shrunk if the area is too small for it.
    public static double CornerRadius(double band, double width, double height)
    {
        double half = Math.Min(width, height) / 2;
        band = Math.Min(band, half);
        return Math.Max(band, Math.Min(band * (1 + InnerRadiusFactor), half));
    }

    // How bright the light is at a point (0..1), before brightness: for tests and the pointer dodge.
    public static double AlphaAt(Point p, double width, double height, double band)
    {
        double r = CornerRadius(band, width, height);
        bool inCorner = (p.X < r || p.X > width - r) && (p.Y < r || p.Y > height - r);
        double fromEdge;
        if (inCorner)
        {
            double cx = Math.Clamp(p.X, r, width - r), cy = Math.Clamp(p.Y, r, height - r);
            fromEdge = r - Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy));
        }
        else fromEdge = Math.Min(Math.Min(p.X, width - p.X), Math.Min(p.Y, height - p.Y));
        return Sample(fromEdge / band);
    }

    private static double Sample(double offset)
    {
        if (offset <= 0 || offset >= 1) return 0;
        for (int i = 1; i < Profile.Length; i++)
        {
            if (offset > Profile[i].Offset) continue;
            var (o0, a0) = Profile[i - 1];
            var (o1, a1) = Profile[i];
            return a0 + (a1 - a0) * (offset - o0) / (o1 - o0);
        }
        return 0;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, band = Math.Min(_band, Math.Min(w, h) / 2);
        if (w < 4 || h < 4 || band < 2) return;
        double r = CornerRadius(band, w, h);

        var linear = new GradientStopCollection();
        foreach (var (offset, alpha) in Profile) linear.Add(new GradientStop(WithAlpha(alpha), offset));
        linear.Freeze();

        LinearGradientBrush Edge(Point start, Point end)
        {
            var b = new LinearGradientBrush(linear, start, end);
            b.Freeze();
            return b;
        }

        // Straight edges between the corners, each fading inwards.
        if (w > 2 * r)
        {
            dc.DrawRectangle(Edge(new Point(0, 0), new Point(0, 1)), null, new Rect(r, 0, w - 2 * r, band));
            dc.DrawRectangle(Edge(new Point(0, 1), new Point(0, 0)), null, new Rect(r, h - band, w - 2 * r, band));
        }
        if (h > 2 * r)
        {
            dc.DrawRectangle(Edge(new Point(0, 0), new Point(1, 0)), null, new Rect(0, r, band, h - 2 * r));
            dc.DrawRectangle(Edge(new Point(1, 0), new Point(0, 0)), null, new Rect(w - band, r, band, h - 2 * r));
        }

        // Corners: the same profile measured inwards from a circle of radius r.
        var radial = new GradientStopCollection();
        for (int i = Profile.Length - 1; i >= 0; i--)
            radial.Add(new GradientStop(WithAlpha(Profile[i].Alpha), 1 - Profile[i].Offset * band / r));
        radial.Insert(0, new GradientStop(WithAlpha(0), 0));
        radial.Freeze();

        void Corner(double cx, double cy, Rect clip)
        {
            var brush = new RadialGradientBrush(radial)
            {
                MappingMode = BrushMappingMode.Absolute,
                Center = new Point(cx, cy),
                GradientOrigin = new Point(cx, cy),
                RadiusX = r,
                RadiusY = r
            };
            brush.Freeze();
            dc.PushClip(new RectangleGeometry(clip));
            dc.DrawEllipse(brush, null, new Point(cx, cy), r, r);
            dc.Pop();
        }

        Corner(r, r, new Rect(0, 0, r, r));
        Corner(w - r, r, new Rect(w - r, 0, r, r));
        Corner(r, h - r, new Rect(0, h - r, r, r));
        Corner(w - r, h - r, new Rect(w - r, h - r, r, r));
    }

    private Color WithAlpha(double alpha) => Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), _color.R, _color.G, _color.B);
}
