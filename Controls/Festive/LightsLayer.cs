using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgyPet.Controls.Festive;

// Draws a LightString: the wire, then each bulb hanging from its own point on it.
public sealed class LightsLayer : FrameworkElement
{
    private static readonly Color[] Palette =
    {
        Color.FromRgb(0xFF, 0x3B, 0x30), Color.FromRgb(0xFF, 0xB3, 0x1A), Color.FromRgb(0x2E, 0xD1, 0x5B),
        Color.FromRgb(0x2F, 0x8C, 0xFF), Color.FromRgb(0xFF, 0x5C, 0xC8)
    };
    private static readonly Pen WireShadow = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), 2.6));
    private static readonly Pen Wire = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x2A, 0x6B, 0x3C)), 1.5));
    private static readonly Brush Socket = Frozen(new SolidColorBrush(Color.FromRgb(0x1E, 0x4F, 0x2C)));
    private static readonly Brush Shine = Frozen(new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)));
    private static readonly Geometry BulbShape = Frozen(Geometry.Parse("M -2.6,4.6 C -5.6,8 -5.2,13.4 0,18 C 5.2,13.4 5.6,8 2.6,4.6 Z"));
    private static readonly Geometry SocketShape = Frozen(new RectangleGeometry(new Rect(-2.5, -.5, 5, 5.6), 1.2, 1.2));
    private static readonly Brush[] Unlit = new Brush[LightString.Colours], Lit = new Brush[LightString.Colours], Glow = new Brush[LightString.Colours];

    static LightsLayer()
    {
        for (int i = 0; i < LightString.Colours; i++)
        {
            var c = Palette[i];
            Color Mix(Color to, double t) => Color.FromRgb((byte)(c.R + (to.R - c.R) * t), (byte)(c.G + (to.G - c.G) * t), (byte)(c.B + (to.B - c.B) * t));
            Unlit[i] = Frozen(new SolidColorBrush(Mix(Colors.Black, .62)));
            var lit = new RadialGradientBrush { Center = new Point(.5, .42), GradientOrigin = new Point(.5, .42), RadiusX = .7, RadiusY = .7 };
            lit.GradientStops.Add(new GradientStop(Mix(Colors.White, .75), 0));
            lit.GradientStops.Add(new GradientStop(Mix(Colors.White, .15), .55));
            lit.GradientStops.Add(new GradientStop(c, 1));
            Lit[i] = Frozen(lit);
            var glow = new RadialGradientBrush();
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(150, c.R, c.G, c.B), 0));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(52, c.R, c.G, c.B), .45));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            Glow[i] = Frozen(glow);
        }
    }

    // Each colour's bulb, lit and unlit, drawn once: far cheaper than 40 sets of gradients a frame.
    private const double ArtHalf = 22, ArtTop = -11;
    private readonly ImageSource[] _lit = new ImageSource[LightString.Colours], _unlit = new ImageSource[LightString.Colours];
    private double _artScale;
    private Geometry? _wire;
    private int _wireWidth;

    public LightString? Lights { get; set; }

    public LightsLayer() { IsHitTestVisible = false; }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    protected override void OnRender(DrawingContext dc)
    {
        var l = Lights;
        if (l == null || l.Hang <= 0 || l.Width <= 0) return;
        if (_wire == null || _wireWidth != l.Width) BuildWire(l);

        BuildArt();
        // Drops in from above, with a small bounce.
        double h = l.Hang, drop = h >= 1 ? 0 : -(1 - Math.Sin(h * Math.PI / 2)) * 60 + Math.Sin(h * Math.PI) * 4;
        dc.PushTransform(new TranslateTransform(0, drop));
        dc.DrawGeometry(null, WireShadow, _wire);
        dc.DrawGeometry(null, Wire, _wire);
        foreach (var b in l.Bulbs)
        {
            dc.PushOpacity(b.Dim);
            dc.PushTransform(new TranslateTransform(b.X, b.Y));
            dc.PushTransform(new RotateTransform(b.Angle * 180 / Math.PI));
            double on = Math.Clamp(b.Bright, 0, 1);
            var art = new Rect(-ArtHalf, ArtTop, ArtHalf * 2, ArtHalf * 2);
            if (b.Flash > 0) dc.DrawEllipse(Glow[b.Colour], null, new Point(0, 11), 20 + 8 * b.Flash, 20 + 8 * b.Flash);
            if (on < .98) dc.DrawImage(_unlit[b.Colour], art);
            if (on >= .98) dc.DrawImage(_lit[b.Colour], art);
            else if (on > .02) { dc.PushOpacity(on); dc.DrawImage(_lit[b.Colour], art); dc.Pop(); }
            dc.Pop(); dc.Pop(); dc.Pop();
        }
        dc.Pop();
    }

    private void BuildArt()
    {
        double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (scale == _artScale) return;
        _artScale = scale;
        // Twice the pixels, so a swinging bulb stays smooth.
        double k = scale * 2;
        ImageSource Draw(int colour, bool lit)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.PushTransform(new TranslateTransform(ArtHalf, -ArtTop));
                if (lit) dc.DrawEllipse(Glow[colour], null, new Point(0, 11), 20, 20);
                dc.DrawGeometry(lit ? Lit[colour] : Unlit[colour], null, BulbShape);
                dc.DrawGeometry(Socket, null, SocketShape);
                dc.DrawEllipse(Shine, null, new Point(-1.7, 9), .8, 1.7);
                dc.Pop();
            }
            int px = (int)Math.Ceiling(ArtHalf * 2 * k);
            var bmp = new RenderTargetBitmap(px, px, 96 * k, 96 * k, PixelFormats.Pbgra32);
            bmp.Render(v);
            return Frozen(bmp);
        }
        for (int i = 0; i < LightString.Colours; i++) { _lit[i] = Draw(i, true); _unlit[i] = Draw(i, false); }
    }

    private void BuildWire(LightString l)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, l.WireY(0)), false, false);
            for (double x = 4; x <= l.Width; x += 4) ctx.LineTo(new Point(x, l.WireY(x)), true, true);
        }
        geo.Freeze();
        _wire = geo; _wireWidth = l.Width;
    }
}
