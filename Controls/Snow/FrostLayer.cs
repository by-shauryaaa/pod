using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgyPet.Controls.Snow;

// Frost over the pod's shell (docs/snow-plan.md). Sits above the cards and never takes the pointer, which wipes it
// clear like breath on a window until it freezes over again.
public sealed class FrostLayer : FrameworkElement
{
    private const double Cell = 2, WipeRadius = 11, RefreezeSeconds = 14, SeamHalf = 14;
    private const int MaskWidth = 700, MaskHeight = (int)(PodVisualSpec.ShellHeight / Cell);

    // How bare each 2 × 2 DIP cell is, 1 being wiped clean; the middle column is the shell's centre.
    private readonly float[] _wiped = new float[MaskWidth * MaskHeight];
    private bool _anyWiped;
    private FrostField? _left, _right;
    private double _scale;
    private WriteableBitmap? _bitmap;
    private int[] _pixels = Array.Empty<int>();
    private int _pixelWidth, _pixelHeight;
    private double _width, _drawnLevel = -1, _drawnWidth = -1, _sinceRefreeze;
    private bool _wipedChanged;

    public double Level { get; private set; }

    public FrostLayer()
    {
        IsHitTestVisible = false;
        Height = PodVisualSpec.ShellHeight;
        Visibility = Visibility.Collapsed;
    }

    public double WipedAt(double x, double y) => Cellular(x, y) is int i ? _wiped[i] : 0;

    private int? Cellular(double x, double y)
    {
        int cx = (int)Math.Floor((x - _width / 2) / Cell) + MaskWidth / 2, cy = (int)Math.Floor(y / Cell);
        return cx < 0 || cx >= MaskWidth || cy < 0 || cy >= MaskHeight ? null : cy * MaskWidth + cx;
    }

    // Shell coordinates: wipes a stroke from one point to the other.
    public void Wipe(Point from, Point to)
    {
        double length = (to - from).Length;
        int steps = Math.Max(1, (int)Math.Ceiling(length / 3));
        for (int s = 0; s <= steps; s++)
        {
            Point p = from + (to - from) * s / steps;
            for (double y = p.Y - WipeRadius; y <= p.Y + WipeRadius; y += Cell)
                for (double x = p.X - WipeRadius; x <= p.X + WipeRadius; x += Cell)
                {
                    if (Cellular(x, y) is not int i) continue;
                    double d = Math.Sqrt((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y));
                    Bare(i, Math.Clamp((WipeRadius - d) / 5, 0, 1));
                }
        }
    }

    // Keeps the columns from x0 to x1 bare, as under an open card.
    public void ClearColumns(double x0, double x1, double amount)
    {
        for (double y = Cell / 2; y < PodVisualSpec.ShellHeight; y += Cell)
            for (double x = x0; x <= x1; x += Cell)
                if (Cellular(x, y) is int i) Bare(i, Math.Min(1, _wiped[i] + amount));
    }

    private void Bare(int i, double v)
    {
        if (v <= _wiped[i]) return;
        _wiped[i] = (float)v;
        _anyWiped = _wipedChanged = true;
    }

    public void Clear()
    {
        Array.Clear(_wiped);
        _anyWiped = false;
        Level = 0;
        Visibility = Visibility.Collapsed;
    }

    // Freezes over what was wiped, and redraws if anything would look different.
    public void Update(double dt, double level, double width)
    {
        Level = level; _width = width;
        _sinceRefreeze += dt;
        if (_anyWiped && _sinceRefreeze > .06)
        {
            float f = (float)(_sinceRefreeze / RefreezeSeconds);
            _sinceRefreeze = 0;
            _anyWiped = false;
            for (int i = 0; i < _wiped.Length; i++)
                if (_wiped[i] > 0) { _wiped[i] = Math.Max(0, _wiped[i] - f); _anyWiped = true; }
            _wipedChanged = true;
        }
        else if (!_anyWiped) _sinceRefreeze = 0;

        bool show = level > .004 && width > 2;
        Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) { _drawnLevel = -1; return; }
        Width = width;
        if (!_wipedChanged && Math.Abs(level - _drawnLevel) < .002 && width == _drawnWidth) return;
        Paint(level, width);
        _drawnLevel = level; _drawnWidth = width; _wipedChanged = false;
        InvalidateVisual();
    }

    private void Paint(double level, double width)
    {
        double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (scale <= 0) scale = 1;
        if (_left == null || _right == null || _scale != scale)
        {
            _scale = scale;
            // Less on the left, where a card's icon is.
            _left = new FrostField(scale, .75, 7);
            _right = new FrostField(scale, 1.3, 23);
            _bitmap = null;
        }
        int w = Math.Max(1, (int)Math.Ceiling(width * scale)), h = _left.Height;
        if (_bitmap == null || w > _pixelWidth || h != _pixelHeight)
        {
            _pixelWidth = (w + 255) / 256 * 256; _pixelHeight = h;
            _pixels = new int[_pixelWidth * h];
            _bitmap = new WriteableBitmap(_pixelWidth, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32, null);
        }

        double seam = width / 2;
        for (int py = 0; py < h; py++)
        {
            double y = (py + .5) / scale;
            for (int px = 0; px < w; px++)
            {
                double x = (px + .5) / scale;
                double near = Math.Min(x, width - x);
                double outline = Math.Clamp(FrostField.Depth(near, y) * scale + .5, 0, 1);
                int at = py * _pixelWidth + px;
                if (near < 0 || outline <= 0) { _pixels[at] = 0; continue; }

                Sample(_left, x, py, level, out double ll, out double lh);
                double line = ll, haze = lh;
                double t = Math.Clamp((x - seam + SeamHalf) / (2 * SeamHalf), 0, 1);
                if (t > 0)
                {
                    Sample(_right, width - x, py, level, out double rl, out double rh);
                    line = ll + (rl - ll) * t; haze = lh + (rh - lh) * t;
                }
                double bare = _anyWiped ? Wiped(x, y) : 0;
                double k = outline * (1 - bare);
                line *= k; haze *= k;
                // Pale blue haze under white crystals; the blue is what shows on a white card.
                double a = haze + line * (1 - haze), under = haze * (1 - line);
                int A = (int)(a * 255 + .5);
                int R = (int)(under * 168 + line * 250 + .5), G = (int)(under * 204 + line * 253 + .5), B = (int)(under * 244 + line * 255 + .5);
                _pixels[at] = A << 24 | Math.Min(R, A) << 16 | Math.Min(G, A) << 8 | Math.Min(B, A);
            }
        }
        _bitmap.WritePixels(new Int32Rect(0, 0, w, h), _pixels, _pixelWidth * 4, 0);
    }

    private static void Sample(FrostField f, double x, int py, double level, out double line, out double haze)
    {
        int fx = (int)(x * f.Width / FrostField.Length);
        if (fx < 0 || fx >= f.Width) { line = haze = 0; return; }
        int i = py * f.Width + fx;
        line = f.Line[i] * Math.Clamp((level - f.LineBirth[i]) / FrostField.Fade, 0, 1);
        haze = f.Haze[i] * Math.Clamp((level - f.HazeBirth[i]) / FrostField.Fade, 0, 1);
    }

    // Bilinear, so the wiped edge is soft.
    private double Wiped(double x, double y)
    {
        double gx = (x - _width / 2) / Cell + MaskWidth / 2 - .5, gy = y / Cell - .5;
        int x0 = (int)Math.Floor(gx), y0 = (int)Math.Floor(gy);
        double tx = gx - x0, ty = gy - y0;
        double At(int cx, int cy) => cx < 0 || cx >= MaskWidth ? 0 : _wiped[Math.Clamp(cy, 0, MaskHeight - 1) * MaskWidth + cx];
        double top = At(x0, y0) + (At(x0 + 1, y0) - At(x0, y0)) * tx;
        double bottom = At(x0, y0 + 1) + (At(x0 + 1, y0 + 1) - At(x0, y0 + 1)) * tx;
        return top + (bottom - top) * ty;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_bitmap == null || _drawnWidth <= 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, _drawnWidth, PodVisualSpec.ShellHeight)));
        dc.DrawImage(_bitmap, new Rect(0, 0, _bitmap.Width, _bitmap.Height));
        dc.Pop();
    }
}
