using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls;

// The pill every mod's bars share: 184 × 20, radius 10, a black 12 % track, and a fill in the card's colour mixed with white, on which black
// text stays above 7:1.
internal static class PodPill
{
    public const double Width = 184, Height = 20, Radius = 10, TextSize = 10, LineHeight = 13, IconSize = 12, Gap = 6;
    public const double FillMs = 180, SlideMs = 300;
    public static readonly Brush Track = Frozen(Color.FromArgb(31, 0, 0, 0));

    public static Brush Soft(Color surface) => Frozen(MixWith(surface, .52));

    // The colour with some white in it. 1 is the colour itself.
    public static Color MixWith(Color colour, double share)
    {
        byte Part(byte c) => (byte)Math.Round(c * share + 255 * (1 - share));
        return Color.FromRgb(Part(colour.R), Part(colour.G), Part(colour.B));
    }

    public static Brush Frozen(Color colour) { var brush = new SolidColorBrush(colour); brush.Freeze(); return brush; }

    // The part of the pill that's filled, from the left.
    public static void Fill(DrawingContext draw, Brush brush, double share)
    {
        if (share <= 0) return;
        draw.DrawRoundedRectangle(brush, null, new Rect(0, 0, Width * Math.Min(share, 1), Height), Radius, Radius);
    }

    public static Rect Words(double left, double right) => new(left, (Height - LineHeight) / 2, Math.Max(0, right - left), LineHeight);
}
