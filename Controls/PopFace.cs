using System.Globalization;
using System.Windows;
using System.Windows.Media;
using AgyPet.Modules.SystemMod;
using static AgyPet.Controls.Keyframes;

namespace AgyPet.Controls;

// Draws one System pop-up, short or full, at a moment of its animation. Looks, sizes and timings are from
// docs/mockups/system-card.html. The drawing objects are reused from frame to frame.
internal sealed class PopFace
{
    public const double Height = PodVisualSpec.CardHeightCollapsed;
    private const double LetterSize = 29, PercentSize = 15, Tight = -.03 * LetterSize, Baseline = 30.5, PercentBaseline = 29;
    private const double TextLeft = 13, BigRight = 11, MaxName = 90, PillHeight = 30, PillRight = 5;
    private static readonly Brush LiveDot = Frozen(PodPalette.Red);

    private readonly StreamGeometry[] _shapes = new StreamGeometry[5];
    private readonly Dictionary<(string, double, bool), FormattedText> _texts = new();
    private int _used;
    private DrawingContext _draw = null!;
    private double _ms;

    // How long the animation runs.
    public static double Duration(PopKind kind) => kind switch
    {
        PopKind.CapsOn or PopKind.CapsOff or PopKind.NumOn => 740,
        PopKind.NumOff => 880,
        PopKind.PluggedIn or PopKind.BatteryLow or PopKind.Online => 960,
        PopKind.Unplugged => 900,
        PopKind.LowSaver or PopKind.Saver or PopKind.NoInternet => 1400,
        PopKind.LastWarning => 1280,
        PopKind.Full => 1020,
        PopKind.SignIn => 1700,
        PopKind.PlaneOn => 1350,
        PopKind.PlaneOff => 1410,
        PopKind.Update => 1210,
        _ => 3000
    };

    // The one word a short card says, if any.
    private static string Word(PopKind kind, string title) => kind switch
    {
        PopKind.SignIn => "Sign in",
        PopKind.Update => "Update",
        PopKind.Mic or PopKind.Camera or PopKind.MicAndCamera => title,
        _ => ""
    };

    public static double ShortWidth(PopKind kind, string title) => kind switch
    {
        PopKind.CapsOn => 81,
        PopKind.CapsOff => 66,
        PopKind.NumOn => 68,
        PopKind.NumOff => 61,
        PopKind.PluggedIn or PopKind.LowSaver or PopKind.Saver => 90,
        PopKind.Unplugged or PopKind.BatteryLow or PopKind.LastWarning or PopKind.Full => 76,
        PopKind.SignIn => Math.Ceiling(Text("Sign in", 12, true, 1).WidthIncludingTrailingWhitespace + 7 + 29) + 26,
        PopKind.Update => Math.Ceiling(Text("Update", 12, true, 1).WidthIncludingTrailingWhitespace + 7 + 27) + 26,
        PopKind.Mic or PopKind.Camera or PopKind.MicAndCamera =>
            Math.Ceiling(Math.Min(MaxName, Text(title, 13, true, 1).WidthIncludingTrailingWhitespace) + 9 + PillWidth(kind)) + 19,
        _ => 40
    };

    private static double PillWidth(PopKind kind) => kind == PopKind.MicAndCamera ? 79 : 54;

    // size: what the card is now; width: what it settles at. ms past the end gives the resting look.
    // shown: the full card's words fading in.
    public void Draw(DrawingContext draw, Size size, double width, SystemPop pop, string title, string detail, bool full, double ms, double shown, double dpi)
    {
        (_draw, _ms, _used) = (draw, ms, 0);
        var kind = pop.Kind;
        var spec = pop.Spec;
        var card = new RectangleGeometry(new Rect(size), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius);
        card.Freeze();
        if (spec.IsBattery) { draw.PushClip(card); Fill(pop, size); draw.Pop(); }
        if (kind == PopKind.Online && ms < 460)
        {
            draw.PushClip(card);
            draw.DrawRectangle(Frozen(PodPalette.Canary), null, new Rect(size));
            Sweep(PodPalette.Green, size, Mix(-1.02, 0, Progress(ms, 0, 460, Bezier.Out)));
            draw.Pop();
        }
        if (shown < 1) draw.PushOpacity(shown);
        // The pull of the plug, the shiver at 10% and the bounce when it's full.
        var whole = Matrix.Identity;
        if (kind == PopKind.Unplugged) whole.Translate(Value(Progress(ms, 160, 420, Bezier.Linear), [0, 0, .3, 7, .65, -3, 1, 0]), 0);
        if (kind == PopKind.LastWarning) whole.Translate(Value(Progress(ms, 900, 380, Bezier.Linear), [0, 0, .2, -4, .4, 4, .6, -3, .8, 3, 1, 0]), 0);
        if (kind == PopKind.Full)
        {
            double p = Progress(ms, 700, 320, Bezier.Linear);
            whole.ScaleAt(Value(p, [0, 1, .5, 1.05, 1, 1]), Value(p, [0, 1, .5, .92, 1, 1]), width / 2, Height / 2);
        }
        if (!whole.IsIdentity) draw.PushTransform(new MatrixTransform(whole));

        double bigLeft = Big(pop, width, title, full, dpi);
        if (full)
        {
            double room = Math.Max(1, bigLeft - TextLeft - 4);
            Words(title, 12, true, TextLeft, 5, 16, room, dpi);
            Words(detail, 10, false, TextLeft, 22, 13, room, dpi);
        }
        if (!whole.IsIdentity) draw.Pop();
        if (shown < 1) draw.Pop();
        _draw = null!;
    }

    // Lets go of everything that was made for the last pop-up.
    public void Drop()
    {
        Array.Clear(_shapes);
        _texts.Clear();
    }

    // The charge, as wide as it is full.
    private void Fill(SystemPop pop, Size size)
    {
        double to = pop.Percent, level = to;
        switch (pop.Kind)
        {
            case PopKind.PluggedIn: level = Value(Progress(_ms, 160, 800, Bezier.Out), [0, 0, .7, Math.Min(100, to + 16), 1, to]); break;
            case PopKind.BatteryLow or PopKind.LastWarning or PopKind.Full:
                level = Mix(From(pop), to, Progress(_ms, 160, 800, Bezier.Out)); break;
        }
        var colour = pop.Spec.Fill;
        if (pop.Kind == PopKind.Unplugged) colour = Blend(PodPalette.Green, colour, Progress(_ms, 200, 700, Bezier.Linear));
        Sweep(colour, size, Math.Min(level, 100) / 100 - 1);
    }

    private void Sweep(Color colour, Size size, double shift) =>
        _draw.DrawRoundedRectangle(Frozen(colour), null, new Rect(shift * size.Width, 0, size.Width, size.Height), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius);

    // Where the number counts from.
    private static double From(SystemPop pop) => pop.Kind switch
    {
        PopKind.PluggedIn => 0,
        PopKind.BatteryLow => Math.Min(100, pop.Percent + 32),
        PopKind.LastWarning => pop.Percent + 20,
        PopKind.Full => 88,
        _ => pop.Percent
    };

    // The picture. Returns where it begins, which is where the words of a full card must end.
    private double Big(SystemPop pop, double width, string title, bool full, double dpi)
    {
        switch (pop.Kind)
        {
            case PopKind.CapsOn: return Jump("abc", "ABC", 250, 900, width, full);
            case PopKind.CapsOff: return Jump("ABC", "abc", 900, 250, width, full);
            case PopKind.NumOn: return Jump("123", "123", 200, 900, width, full);
            case PopKind.NumOff:
                double left = Jump("123", "123", 900, 200, width, full);
                if (!full && Progress(_ms, 620, 260, Bezier.Out) is > 0 and var drawn)
                {
                    double line = (width - 24) * drawn;
                    _draw.DrawRoundedRectangle(Brushes.Black, null, new Rect((width - line) / 2, 19, line, 2.5), 1.25, 1.25);
                }
                return left;
            case PopKind.Mic or PopKind.Camera or PopKind.MicAndCamera: return Live(pop.Kind, width, title, full, dpi);
            case PopKind.SignIn:
            {
                double p = Progress(_ms, 200, 1500, Bezier.EaseInOut);
                return Labelled("Sign in", SystemShapes.SignIn, full ? 31 : 29, Value(p, [0, 100, .3, 700, .55, 200, .8, 700, 1, 500]), 0, width, full, dpi);
            }
            case PopKind.Update:
            {
                double weight = Value(Progress(_ms, 160, 1050, Bezier.EaseInOut), [0, 100, .8, 700, 1, 600]);
                return Labelled("Update", SystemShapes.Restart, full ? 29 : 27, weight, Value(Progress(_ms, 160, 1000, Bezier.Out), [0, -400, .8, 18, 1, 0]), width, full, dpi);
            }
            case PopKind.PlaneOn or PopKind.PlaneOff:
            {
                double centre = full ? width - BigRight - 14.5 : width / 2;
                if (pop.Kind == PopKind.PlaneOn) TakeOff(centre); else Land(centre);
                return centre - 14.5;
            }
            case PopKind.Online or PopKind.NoInternet:
            {
                double centre = full ? width - BigRight - 15 : width / 2;
                Bars(pop.Kind == PopKind.Online, centre);
                return centre - 15;
            }
            default: return Charge(pop, width, full);
        }
    }

    // Three letters that hop from one shape to another, one after the other.
    private double Jump(string from, string to, double before, double after, double width, bool full)
    {
        bool up = after > before;
        Span<double> weights = stackalloc double[3], advances = stackalloc double[3];
        double total = 0;
        for (int i = 0; i < 3; i++)
        {
            double at = 180 + i * 90, p = Progress(_ms, at, 380, Bezier.EaseOut);
            weights[i] = p < .42 ? Mix(before, up ? 900 : before, p / .42)
                : Mix(up ? 900 : before, after, Bezier.EaseIn.At((p - .42) / .58));
            char c = _ms < at + 90 ? from[i] : to[i];
            total += advances[i] = ShapeBlend.LetterAdvance(c, weights[i]) * LetterSize + Tight;
        }
        double left = full ? width - BigRight - total : (width - total) / 2, x = left;
        for (int i = 0; i < 3; i++)
        {
            double at = 180 + i * 90, p = Progress(_ms, at, 380, Bezier.EaseOut), peak = up ? -11 : -5, land = up ? 0 : 2;
            double y, squash; // squash: 0 to 1, how much of scale(1.06, .9)
            if (p < .42) (y, squash) = (Mix(0, peak, p / .42), 0);
            else if (p < .8) { double q = Bezier.EaseIn.At((p - .42) / .38); (y, squash) = (Mix(peak, land, q), q); }
            else { double q = (p - .8) / .2; (y, squash) = (Mix(land, 0, q), 1 - q); }
            var move = Matrix.Identity;
            move.ScaleAt(1 + .06 * squash, 1 - .1 * squash, advances[i] / 2, 20 - Baseline);
            move.Translate(x, Baseline + y);
            Letter(_ms < at + 90 ? from[i] : to[i], weights[i], LetterSize, move);
            x += advances[i];
        }
        return left;
    }

    // The number, with a bolt or a leaf when there's something to add. It gets thinner as the battery runs down.
    private double Charge(SystemPop pop, double width, bool full)
    {
        double k = Math.Clamp((_ms - 160) / 700, 0, 1), from = From(pop);
        int value = (int)Math.Round(from + (pop.Percent - from) * (1 - Math.Pow(1 - k, 3)));
        double weight = 150 + 7.5 * value;
        bool bolt = pop.Kind == PopKind.PluggedIn, leaf = pop.Kind is PopKind.LowSaver or PopKind.Saver;
        double icon = bolt ? 19 : leaf ? 21 : 0;
        bool percent = pop.Kind != PopKind.Full;

        Span<char> digits = stackalloc char[3];
        value.TryFormat(digits, out int count, provider: CultureInfo.InvariantCulture);
        double total = icon;
        for (int i = 0; i < count; i++) total += ShapeBlend.LetterAdvance(digits[i], weight) * LetterSize + Tight;
        if (percent) total += ShapeBlend.LetterAdvance('%', weight) * PercentSize;
        double left = full ? width - BigRight - total : (width - total) / 2, x = left;

        if (bolt)
        {
            double p = Progress(_ms, 120, 760, Bezier.EaseInOut), q = Progress(_ms, 120, 520, Bezier.EaseIn);
            double scale = Value(q, [0, 1.5, .6, 1, .75, 1.35, 1, 1]);
            Icon(SystemShapes.Bolt, Value(p, [0, 100, .5, 100, .8, 700, 1, 600]), Value(p, [0, 0, .5, 0, .8, 1, 1, 1]), 18, x + 9, 20 + Value(q, [0, -34, .6, 0, 1, 0]), scale, 0);
        }
        else if (leaf)
        {
            double p = Progress(_ms, 200, 1200, Bezier.EaseInOut), q = Progress(_ms, 200, 620, Bezier.Spring);
            Icon(SystemShapes.Leaf, Value(p, [0, 100, .45, 200, .85, 700, 1, 500]), Value(p, [0, 0, .45, 0, .85, 1, 1, 1]), 19, x + 9.5, 20 + Mix(20, 0, q), q, Mix(-120, 0, q));
        }
        x += icon;
        for (int i = 0; i < count; i++)
        {
            Letter(digits[i], weight, LetterSize, new Matrix(1, 0, 0, 1, x, Baseline));
            x += ShapeBlend.LetterAdvance(digits[i], weight) * LetterSize + Tight;
        }
        if (percent) Letter('%', weight, PercentSize, new Matrix(1, 0, 0, 1, x, PercentBaseline));
        return left;
    }

    // A word and an icon on the short card; only the icon on the full one.
    private double Labelled(string word, int icon, double size, double weight, double angle, double width, bool full, double dpi)
    {
        double left = width - BigRight - size;
        if (!full)
        {
            double text = Text(word, 12, true, dpi).WidthIncludingTrailingWhitespace;
            left = (width - text - 7 - size) / 2 + text + 7;
            Words(word, 12, true, left - 7 - text, 12, 16, text + 1, dpi);
        }
        Icon(icon, weight, 1, size, left + size / 2, 20, 1, angle);
        return left;
    }

    // Who's listening or watching: a black pill that opens from its red dot, which blinks.
    private double Live(PopKind kind, double width, string title, bool full, double dpi)
    {
        double pill = PillWidth(kind), left = width - PillRight - pill, top = (Height - PillHeight) / 2;
        if (!full) Words(title, 13, true, 14, 12, 16, left - 9 - 14, dpi);
        double open = Mix(PillHeight, pill, Progress(_ms, 260, 380, Bezier.Out)), from = left + pill - open;
        var shape = new RectangleGeometry(new Rect(from, top, open, PillHeight), PillHeight / 2, PillHeight / 2);
        shape.Freeze();
        _draw.PushClip(shape);
        _draw.DrawRectangle(Brushes.Black, null, new Rect(from, top, open, PillHeight));
        double blink = _ms is > 300 and < 3000 ? Value((_ms - 300) % 900 / 900, [0, 1, .5, .15, 1, 1]) : 1;
        _draw.PushOpacity(blink);
        _draw.DrawEllipse(LiveDot, null, new Point(left + 15, 20), 4, 4);
        _draw.Pop();
        double x = left + 25 + 9.5;
        if (kind != PopKind.Camera) { Icon(SystemShapes.Mic, 500, 1, 19, x, 20, 1, 0, Brushes.White); x += 25; }
        if (kind != PopKind.Mic) Icon(SystemShapes.Camera, 500, 1, 19, x, 20, 1, 0, Brushes.White);
        _draw.Pop();
        return left;
    }

    // Wi-Fi's bars filling up from the dot, or going out one by one until it's crossed out.
    private void Bars(bool on, double centre)
    {
        double p = Math.Clamp((_ms - 200) / (on ? 760 : 900), 0, 1);
        int step = Math.Min((int)(p * 4), 4);
        ReadOnlySpan<double> reach = [0, .22, .46, .70, 1];
        double radius = 30 * reach[on ? step : 4 - step];
        if (radius > 0)
        {
            var circle = new EllipseGeometry(new Point(centre, 5 + 30 * .82), radius, radius);
            circle.Freeze();
            if (on && step == 4) Symbol(MaterialSymbols.Wifi, centre, 1);
            else { _draw.PushClip(circle); Symbol(MaterialSymbols.Wifi, centre, 1); _draw.Pop(); }
        }
        if (on || _ms < 1100) return;
        double q = Progress(_ms, 1100, 300, Bezier.Spring);
        _draw.PushOpacity(Math.Clamp(q, 0, 1));
        Symbol(MaterialSymbols.WifiOff, centre, Mix(.6, 1, q));
        _draw.Pop();
    }

    private void Symbol(Geometry symbol, double centre, double scale)
    {
        double s = 30 / 960.0 * scale;
        _draw.PushTransform(new MatrixTransform(s, 0, 0, s, centre - 480 * s, 20 + 480 * s));
        _draw.DrawGeometry(Brushes.Black, null, symbol);
        _draw.Pop();
    }

    private void TakeOff(double centre)
    {
        double p = Progress(_ms, 100, 1250, Bezier.EaseInOut), q = Progress(_ms, 100, 900, Bezier.EaseOut);
        Icon(SystemShapes.Plane, Value(p, [0, 100, .4, 150, .85, 700, 1, 600]), Value(p, [0, 0, .4, 0, .85, 1, 1, 1]), 29,
            centre + Value(q, [0, -150, .55, -40, .85, 4, 1, 0]), 20 + Value(q, [0, 26, .55, 9, .85, -4, 1, 0]), 1, Value(q, [0, 78, .55, 70, .85, 38, 1, 45]));
    }

    // The plane levels out, then a line cuts across it from corner to corner.
    private void Land(double centre)
    {
        double p = Progress(_ms, 160, 1250, Bezier.EaseInOut), across = Value(Progress(_ms, 160, 1250, Bezier.Linear), [0, 0, .45, 0, .8, 2.1, 1, 2.1]) * 29;
        double weight = Value(Progress(_ms, 160, 1250, Bezier.Linear), [0, 700, .45, 700, 1, 400]);
        double left = centre - 14.5, top = 5.5, far = 29 * 3;
        var turn = new RotateTransform(Value(p, [0, 45, .35, -5, .45, 0, 1, 0]), centre, 20);
        _draw.PushTransform(turn);
        if (across < 29 * 2)
        {
            if (across > 0) _draw.PushClip(Corners(new(left + across, top), new(left + far, top), new(left + far, top + far), new(left, top + far), new(left, top + across)));
            Icon(SystemShapes.Plane, weight, 1, 29, centre, 20, 1, 0);
            if (across > 0) _draw.Pop();
        }
        if (across > 0)
        {
            _draw.PushClip(Corners(new(left, top), new(left + across, top), new(left, top + across)));
            Icon(SystemShapes.PlaneOff, weight, 1, 29, centre, 20, 1, 0);
            _draw.Pop();
        }
        _draw.Pop();
    }

    private static Geometry Corners(params Point[] points)
    {
        var shape = new StreamGeometry();
        using (var pen = shape.Open())
        {
            pen.BeginFigure(points[0], true, true);
            pen.PolyLineTo(points[1..], false, false);
        }
        shape.Freeze();
        return shape;
    }

    private StreamGeometry NextShape() => _shapes[_used] is { } made ? _shapes[_used++] : _shapes[_used++] = new StreamGeometry();

    private void Letter(char c, double weight, double size, Matrix move)
    {
        var shape = NextShape();
        ShapeBlend.WriteLetter(shape, c, weight, size);
        _draw.PushTransform(new MatrixTransform(move));
        _draw.DrawGeometry(Brushes.Black, null, shape);
        _draw.Pop();
    }

    private void Icon(int icon, double weight, double fill, double size, double x, double y, double scale, double angle, Brush? brush = null)
    {
        var shape = NextShape();
        ShapeBlend.WriteIcon(shape, icon, weight, fill, size);
        var move = Matrix.Identity;
        move.Rotate(angle);
        move.Scale(scale, scale);
        move.Translate(x, y);
        _draw.PushTransform(new MatrixTransform(move));
        _draw.DrawGeometry(brush ?? Brushes.Black, null, shape);
        _draw.Pop();
    }

    // One line of words, centred in its line height.
    private void Words(string text, double size, bool bold, double x, double top, double lineHeight, double room, double dpi)
    {
        if (!_texts.TryGetValue((text, size, bold), out var block))
        {
            block = Text(text, size, bold, dpi);
            block.MaxLineCount = 1;
            block.Trimming = TextTrimming.CharacterEllipsis;
            _texts[(text, size, bold)] = block;
        }
        if (Math.Abs(block.MaxTextWidth - room) > .01) block.MaxTextWidth = room;
        _draw.DrawText(block, new Point(x, top + (lineHeight - block.Height) / 2));
    }

    private static FormattedText Text(string text, double size, bool bold, double dpi)
    {
        var family = Application.Current?.TryFindResource("Geist") as FontFamily ?? SystemFonts.MessageFontFamily;
        return new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Medium, FontStretches.Normal), size, Brushes.Black, dpi);
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb((byte)Mix(a.R, b.R, t), (byte)Mix(a.G, b.G, t), (byte)Mix(a.B, b.B, t));

    private static SolidColorBrush Frozen(Color colour)
    {
        var brush = new SolidColorBrush(colour);
        brush.Freeze();
        return brush;
    }
}
