using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace AgyPet.Controls.Festive;

// Draws a SkyShow: fireworks & stardust in 2D, Santa's sleigh + 4 reindeer in a compact 3D Viewport3D,
// and falling 3D-projected gift boxes.
public sealed class SkyLayer : Canvas
{
    private const int Shades = 8;
    private const double BoxWidth = 240, BoxHeight = 110;
    private static readonly Color[] SparkColours =
    {
        Color.FromRgb(0xFF, 0xD4, 0x5E), Color.FromRgb(0xFF, 0x5A, 0x5A), Color.FromRgb(0x6C, 0xE5, 0x8B),
        Color.FromRgb(0x6A, 0xB8, 0xFF), Color.FromRgb(0xFF, 0x8A, 0xDB), Colors.White
    };
    private static readonly Brush[,] SparkBrushes = new Brush[SkyShow.Colours, Shades];
    private static readonly Brush NoseGlow = Frozen(new RadialGradientBrush(Color.FromArgb(165, 255, 58, 48), Color.FromArgb(0, 255, 58, 48)));

    static SkyLayer()
    {
        for (int c = 0; c < SkyShow.Colours; c++)
            for (int s = 0; s < Shades; s++)
            {
                var k = SparkColours[c];
                SparkBrushes[c, s] = Frozen(new SolidColorBrush(Color.FromArgb((byte)(255 * (s + 1) / Shades), k.R, k.G, k.B)));
            }
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private sealed class BackdropVisual : FrameworkElement
    {
        public SkyLayer Owner { get; }
        public BackdropVisual(SkyLayer owner) { Owner = owner; IsHitTestVisible = false; }
        protected override void OnRender(DrawingContext dc) => Owner.Render2D(dc);
    }

    private readonly BackdropVisual _backdrop;
    private readonly Viewport3D _viewport;
    private readonly Santa3DTeam _team = new();
    private SkyShow? _show;

    public SkyShow? Show
    {
        get => _show;
        set { _show = value; SyncSanta3D(); }
    }

    public SkyLayer()
    {
        IsHitTestVisible = false;
        _backdrop = new BackdropVisual(this);

        _viewport = new Viewport3D
        {
            Width = BoxWidth,
            Height = BoxHeight,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            Camera = new PerspectiveCamera(new Point3D(10, 8, 365), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 30)
        };
        _viewport.Children.Add(new ModelVisual3D { Content = _team.Root });

        Children.Add(_backdrop);
        Children.Add(_viewport);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        _backdrop.Arrange(new Rect(0, 0, arrangeSize.Width, arrangeSize.Height));
        if (_show is { SantaFlying: true } s)
        {
            var (x, y, _) = s.SantaAt(s.Santa);
            _viewport.Arrange(new Rect(x - BoxWidth / 2, y - BoxHeight / 2, BoxWidth, BoxHeight));
        }
        else
        {
            _viewport.Arrange(new Rect(0, 0, BoxWidth, BoxHeight));
        }
        return arrangeSize;
    }

    public void Refresh()
    {
        SyncSanta3D();
        _backdrop.InvalidateVisual();
    }

    private void SyncSanta3D()
    {
        var s = _show;
        if (s is { SantaFlying: true })
        {
            var (x, y, angle) = s.SantaAt(s.Santa);
            _team.Update(s.SantaDirection, angle, s.Time);
            SetLeft(_viewport, x - BoxWidth / 2);
            SetTop(_viewport, y - BoxHeight / 2);
            if (_viewport.Visibility != Visibility.Visible) _viewport.Visibility = Visibility.Visible;
        }
        else if (_viewport.Visibility != Visibility.Collapsed)
        {
            _viewport.Visibility = Visibility.Collapsed;
        }
    }

    private void Render2D(DrawingContext dc)
    {
        var s = _show;
        if (s == null) return;

        foreach (var d in s.DustTrail)
            dc.DrawEllipse(SparkBrushes[0, Shade(d.Life / d.Max)], null, new Point(d.X, d.Y), d.Size, d.Size);

        foreach (var r in s.Rockets)
        {
            dc.DrawEllipse(SparkBrushes[r.Colour, Shades - 1], null, new Point(r.X, r.Y), 1.6, 1.6);
            dc.DrawEllipse(SparkBrushes[r.Colour, 3], null, new Point(r.X, r.Y + 7), 1.1, 5);
        }

        foreach (var p in s.Sparks)
        {
            if (p.Writes && p.Age < 0) continue;
            double life = p.Life / p.Max * (p.Writes ? .78 + .22 * Math.Sin(s.Time * 4 + p.ToX * 1.7 + p.ToY) : 1);
            dc.DrawEllipse(SparkBrushes[p.Colour, Shade(life)], null, new Point(p.X, p.Y), p.Size, p.Size);
        }

        foreach (var g in s.Gifts)
            Gift3DRenderer.DrawGift3D(dc, g.X, g.Y, g.Size, g.Rx, g.Ry, g.Rz, g.Colour);

        if (s.SantaFlying)
        {
            var (x, y, angle) = s.SantaAt(s.Santa);
            double bob = Math.Sin(s.Time * 5.8 - 3.3) * 1.9;
            double noseDist = 90;
            double nx = x + s.SantaDirection * noseDist * Math.Cos(angle);
            double ny = y - noseDist * Math.Sin(angle) - 3.2 - bob;
            double pulse = 6.5 + 1.4 * Math.Sin(s.Time * 6);
            dc.DrawEllipse(NoseGlow, null, new Point(nx, ny), pulse, pulse);
        }
    }

    private static int Shade(double life) => Math.Clamp((int)(life * Shades), 0, Shades - 1);

    // Points that spell a year across the middle of the sky.
    public static List<(double X, double Y)> YearPoints(int year, int width, int height, int most = 900)
    {
        double size = Math.Min(width / 3.2, height * .42);
        var text = new FormattedText(year.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), size, Brushes.White, 1);
        var geo = text.BuildGeometry(new Point(width / 2.0 - text.Width / 2, height * .42 - text.Height / 2));
        var box = geo.Bounds;
        var points = new List<(double, double)>();
        for (double step = size / 26; ; step *= 1.15)
        {
            points.Clear();
            for (double y = box.Top; y <= box.Bottom; y += step)
                for (double x = box.Left; x <= box.Right; x += step)
                    if (geo.FillContains(new Point(x, y))) points.Add((x, y));
            if (points.Count <= most) return points;
        }
    }
}
