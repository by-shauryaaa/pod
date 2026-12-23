using System.Windows.Media;
using AgyPet.Controls;

namespace AgyPet.Modules.Music;

// Picks the card surface from album art: the dominant hue, lightened until black text keeps 7:1 contrast.
public static class ArtPalette
{
    public static readonly Color Neutral = PodPalette.Paper; // for greyscale art
    public const double TargetLightness = 0.76, MinSaturation = 0.35, MaxSaturation = 0.85, MinContrast = 7.0;

    // Premultiplied BGRA pixels (WPF Pbgra32). Returns null when there are no pixels.
    public static Color? FromPixels(ReadOnlySpan<byte> bgra)
    {
        if (bgra.Length < 4) return null;
        var weight = new double[12];
        var red = new double[12]; var green = new double[12]; var blue = new double[12];
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            double a = bgra[i + 3] / 255.0;
            if (a < 0.5) continue;
            double b = bgra[i] / 255.0 / a, g = bgra[i + 1] / 255.0 / a, r = bgra[i + 2] / 255.0 / a;
            var (h, s, l) = ToHsl(r, g, b);
            // Near-white, near-black and grey pixels say little about the art's colour.
            if (l > 0.92 || l < 0.08 || s < 0.15) continue;
            double w = s * (1 - Math.Abs(l - 0.5) * 2);
            int bin = (int)(h / 30) % 12;
            weight[bin] += w; red[bin] += r * w; green[bin] += g * w; blue[bin] += b * w;
        }
        int best = Array.IndexOf(weight, weight.Max());
        // Too little colour (under ~2 % of an evenly coloured image): treat the art as greyscale.
        if (weight[best] < bgra.Length / 4 * 0.02) return Neutral;
        return Tint(red[best] / weight[best], green[best] / weight[best], blue[best] / weight[best]);
    }

    public static Color Tint(Color color) => Tint(color.R / 255.0, color.G / 255.0, color.B / 255.0);

    public static Color Tint(double r, double g, double b)
    {
        var (h, s, _) = ToHsl(r, g, b);
        s = Math.Clamp(s, MinSaturation, MaxSaturation);
        double l = TargetLightness;
        var color = FromHsl(h, s, l);
        while (ContrastWithBlack(color) < MinContrast && l < 0.98) color = FromHsl(h, s, l += 0.01);
        return color;
    }

    public static Color EnsureContrast(Color color)
    {
        int iterations = 0;
        while (ContrastWithBlack(color) < MinContrast && iterations < 20)
        {
            byte r = (byte)Math.Clamp(Math.Round(color.R + (255 - color.R) * 0.05), 0, 255);
            byte g = (byte)Math.Clamp(Math.Round(color.G + (255 - color.G) * 0.05), 0, 255);
            byte b = (byte)Math.Clamp(Math.Round(color.B + (255 - color.B) * 0.05), 0, 255);
            color = Color.FromRgb(r, g, b);
            iterations++;
        }
        return color;
    }

    public static double ContrastWithBlack(Color color) => (RelativeLuminance(color) + 0.05) / 0.05;

    public static double RelativeLuminance(Color color)
    {
        static double Channel(byte value)
        {
            double c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    public static (double H, double S, double L) ToHsl(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2;
        if (max - min < 1e-9) return (0, 0, l);
        double d = max - min, s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return (h * 60, s, l);
    }

    public static Color FromHsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        var (r, g, b) = (h % 360) switch
        {
            < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x),
            < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x)
        };
        static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return Color.FromRgb(Byte(r + m), Byte(g + m), Byte(b + m));
    }
}
