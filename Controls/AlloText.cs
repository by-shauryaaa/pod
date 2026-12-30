using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace AgyPet.Controls;

// Text in Allo at any weight from 100 to 900. The font comes in nine weights (scripts/Make-Allo.py); a letter uses the nearest one, while its
// width slides between the two around it, so a line of text swells smoothly.
internal static class AlloText
{
    private const double Ascent = 1984 / 2048.0, Height = 2478 / 2048.0;
    private static GlyphTypeface?[]? _cuts;
    private static FontFamily? _family;

    // Allo, then Geist, then whatever Windows has for the script.
    public static FontFamily Family => Application.Current?.TryFindResource("Allo") as FontFamily ?? SystemFonts.MessageFontFamily;

    private static GlyphTypeface?[] Cuts
    {
        get
        {
            var family = Family;
            if (_cuts != null && ReferenceEquals(family, _family)) return _cuts;
            var cuts = new GlyphTypeface?[9];
            for (int i = 0; i < 9; i++)
                cuts[i] = new Typeface(family, FontStyles.Normal, FontWeight.FromOpenTypeWeight(100 * (i + 1)), FontStretches.Normal).TryGetGlyphTypeface(out var face) ? face : null;
            _family = family;
            return _cuts = cuts;
        }
    }

    public static bool Ready => Array.TrueForAll(Cuts, c => c != null);

    // Whether Allo can write all of it, one letter per character.
    public static bool Has(string text)
    {
        if (Cuts[5] is not { } face) return false;
        foreach (char c in text)
            if (char.IsSurrogate(c) || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format
                || !face.CharacterToGlyphMap.ContainsKey(c)) return false;
        return true;
    }

    public static double Baseline(double top, double lineHeight, double size) => top + (lineHeight - Height * size) / 2 + Ascent * size;

    public static double Advance(char c, double weight, double size)
    {
        double at = Math.Clamp(weight, 100, 900) / 100 - 1;
        int low = Math.Min((int)at, 7);
        return size * Keyframes.Mix(Width(Cuts[low], c), Width(Cuts[low + 1], c), at - low);
    }

    private static double Width(GlyphTypeface? face, char c) => face != null && face.CharacterToGlyphMap.TryGetValue(c, out ushort glyph) ? face.AdvanceWidths[glyph] : 0;

    public static double Width(string text, double weight, double size)
    {
        double width = 0;
        foreach (char c in text) width += Advance(c, weight, size);
        return width;
    }

    public static void Letter(DrawingContext draw, char c, double weight, double size, Point at, Brush brush, double dpi)
    {
        if (char.IsWhiteSpace(c) || Cuts[Cut(weight)] is not { } face || !face.CharacterToGlyphMap.TryGetValue(c, out ushort glyph)) return;
        draw.DrawGlyphRun(brush, new GlyphRun(face, 0, false, size, (float)dpi, [glyph], at, [face.AdvanceWidths[glyph] * size], null, null, null, null, null, null));
    }

    private static int Cut(double weight) => (int)Math.Round(Math.Clamp(weight, 100, 900) / 100) - 1;

    // A number that doesn't jump about while it counts: every digit takes the same room.
    public static double NumberWidth(string text, double weight, double size)
    {
        double digit = Digit(weight, size), width = 0;
        foreach (char c in text) width += char.IsAsciiDigit(c) ? digit : Advance(c, weight, size);
        return width;
    }

    public static void Number(DrawingContext draw, string text, double weight, double size, Point at, Brush brush, double dpi)
    {
        double digit = Digit(weight, size), x = at.X;
        foreach (char c in text)
        {
            double own = Advance(c, weight, size), room = char.IsAsciiDigit(c) ? digit : own;
            Letter(draw, c, weight, size, new Point(x + (room - own) / 2, at.Y), brush, dpi);
            x += room;
        }
    }

    private static double Digit(double weight, double size)
    {
        double widest = 0;
        for (char c = '0'; c <= '9'; c++) widest = Math.Max(widest, Advance(c, weight, size));
        return widest;
    }

    // A still line, in any script.
    public static FormattedText Line(string text, double weight, double size, Brush brush, double dpi, double? room = null)
    {
        var line = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(Family, FontStyles.Normal, FontWeight.FromOpenTypeWeight((int)Math.Clamp(Math.Round(weight), 1, 999)), FontStretches.Normal), size, brush, null, TextFormattingMode.Ideal, dpi)
            { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        if (room is { } width) line.MaxTextWidth = Math.Max(1, width);
        return line;
    }
}
