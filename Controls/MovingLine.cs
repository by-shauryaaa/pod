using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using static AgyPet.Controls.Keyframes;

namespace AgyPet.Controls;

// pod's weight animation: new words arrive thin, swell to 900 letter by letter and settle. Only for words that change, never for numbers that tick.
// Scripts Allo doesn't have fade in instead.
internal sealed class MovingLine
{
    public const double Swell = 520, PerLetter = 24, Fade = 180;
    private double _start = double.NegativeInfinity;
    private bool _fades;
    private (string Text, double Weight, double Size, Brush Brush, double Dpi, double Room, FormattedText Line) _still;

    public string Text { get; private set; } = "";
    public double Rest { get; private set; } = 600;
    // When it has settled. No more than this many letters fit on a card, and the rest needn't be waited for.
    private const int MostLetters = 36;
    public double End => _start + (_fades ? Fade : Swell + PerLetter * (Math.Min(Text.Length, MostLetters) - 1));

    public void Set(string text, double rest, bool move, double now)
    {
        Rest = rest;
        if (text == Text) return;
        Text = text;
        if (!move || text.Length == 0) { _start = double.NegativeInfinity; return; }
        _start = now;
        _fades = !AlloText.Has(text);
    }

    // Says the same words again, for a moment that deserves it.
    public void Replay(double rest, double now) { string text = Text; Text = ""; Set(text, rest, true, now); }

    public static double WeightAt(double ms, double rest, double peak = 900)
    {
        double p = Math.Clamp(ms / Swell, 0, 1);
        return p < .4 ? Mix(100, peak, Bezier.EaseOut.At(p / .4)) : Mix(peak, rest, Bezier.EaseInOut.At((p - .4) / .6));
    }

    // How wide it is when it's settled.
    public double Width(double size, double dpi) => Text.Length == 0 ? 0 : AlloText.Line(Text, Rest, size, Brushes.Black, dpi).WidthIncludingTrailingWhitespace;

    public void Draw(DrawingContext draw, Rect room, double size, Brush brush, double now, double dpi, bool centred = false)
    {
        if (Text.Length == 0 || room.Width <= 0) return;
        if (now >= End || _fades)
        {
            if (_still.Line == null || _still.Text != Text || _still.Weight != Rest || _still.Size != size || _still.Brush != brush || _still.Dpi != dpi || Math.Abs(_still.Room - room.Width) > .01)
                _still = (Text, Rest, size, brush, dpi, room.Width, AlloText.Line(Text, Rest, size, brush, dpi, room.Width));
            var line = _still.Line!;
            double x = room.X + (centred ? Math.Max(0, (room.Width - line.WidthIncludingTrailingWhitespace) / 2) : 0);
            // A Windows font can be taller, so the baseline decides, not the box.
            var at = new Point(x, AlloText.Baseline(room.Y, room.Height, size) - line.Baseline);
            bool fading = _fades && now < End;
            if (fading) draw.PushOpacity(Math.Clamp((now - _start) / Fade, 0, 1));
            draw.DrawText(line, at);
            if (fading) draw.Pop();
            return;
        }

        double left = 0, baseline = AlloText.Baseline(room.Y, room.Height, size);
        if (centred)
        {
            for (int i = 0; i < Text.Length && left < room.Width; i++) left += AlloText.Advance(Text[i], WeightAt(now - _start - i * PerLetter, Rest), size);
            left = Math.Max(0, (room.Width - left) / 2);
        }
        draw.PushClip(new RectangleGeometry(new Rect(room.X, room.Y - 2, room.Width, room.Height + 4)));
        for (int i = 0; i < Text.Length && left < room.Width; i++)
        {
            double weight = WeightAt(now - _start - i * PerLetter, Rest);
            AlloText.Letter(draw, Text[i], weight, size, new Point(room.X + left, baseline), brush, dpi);
            left += AlloText.Advance(Text[i], weight, size);
        }
        draw.Pop();
    }
}

// The moving line as a control of its own, for titles.
public sealed class MovingText : MotionElement, IArrives
{
    private readonly MovingLine _line = new();
    private readonly double _size, _spare;
    private readonly Brush _brush;

    // spare: free room to the right, which the words borrow while they're heavier.
    public MovingText(double size, double lineHeight, Brush? brush = null, double spare = 0) { (_size, _brush, _spare) = (size, brush ?? Brushes.Black, spare); Height = lineHeight; }

    // In the middle of all the width it gets, so the words have room to swell to both sides.
    public bool Centred { get; init; }
    public string Text => _line.Text;
    public double Weight => _line.Rest;

    public void Set(string text, double weight = 600, bool move = false, double after = 0)
    {
        if (text == _line.Text && weight == _line.Rest) return;
        InvalidateMeasure();
        _line.Set(text, weight, move && PodMotion.Decorative, Now + after);
        AutomationProperties.SetName(this, text);
        MoveUntil(_line.End);
    }

    object IArrives.What => Text;
    public void Arrive(double after) => Replay(after);

    public void Replay(double after = 0)
    {
        if (!PodMotion.Decorative) return;
        _line.Replay(_line.Rest, Now + after);
        MoveUntil(_line.End);
    }

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new NamedPeer(this, System.Windows.Automation.Peers.AutomationControlType.Text);
    protected override Size MeasureOverride(Size available) =>
        new(double.IsInfinity(available.Width) ? _line.Width(_size, Dpi) : Math.Min(available.Width, _line.Width(_size, Dpi)), Height);
    // Layout can round the width down by part of a pixel, which mustn't cost the last letters.
    protected override void OnRender(DrawingContext draw) => _line.Draw(draw, new Rect(0, 0, ActualWidth + (Centred ? _spare : Math.Max(1, _spare)), ActualHeight), _size, _brush, Now, Dpi, Centred);
}
