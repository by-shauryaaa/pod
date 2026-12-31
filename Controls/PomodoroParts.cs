using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AgyPet.Modules.Pomodoro;
using static AgyPet.Controls.Keyframes;

namespace AgyPet.Controls;

// The parts the Pomodoro card and its full screen share.

// The time in Allo at any weight. Every digit's slot is as wide as the widest digit at that weight, so nothing shifts as it counts.
public sealed class PomodoroDigits : MotionElement
{
    private const double ThumpMs = 260;
    private readonly double _size;
    private double _thumpAt = double.NegativeInfinity;
    private int _changed; // a bit for each character that thumps

    public string Text { get; private set; } = "";
    public double Weight { get; private set; } = PomodoroLook.CardLow;
    public double Size => _size;

    public PomodoroDigits(double size, double lineHeight) { _size = size; Height = lineHeight; }

    // thump: the digits that change give a small knock.
    public void Set(string text, double weight, bool thump)
    {
        weight = Math.Round(weight);
        if (text == Text && weight == Weight) return;
        if (thump && text != Text && text.Length == Text.Length && PodMotion.Decorative)
        {
            _changed = 0;
            for (int i = 0; i < text.Length; i++) if (text[i] != Text[i]) _changed |= 1 << i;
            _thumpAt = Now;
            MoveUntil(_thumpAt + ThumpMs);
        }
        if (text != Text) AutomationProperties.SetName(this, text);
        (Text, Weight) = (text, weight);
        InvalidateMeasure();
        InvalidateVisual();
    }

    private static double Digit(double weight)
    {
        double widest = 0;
        for (char c = '0'; c <= '9'; c++) widest = Math.Max(widest, ShapeBlend.LetterAdvance(c, weight));
        return widest;
    }

    public static double WidthOf(string text, double weight, double size)
    {
        double digit = Digit(weight);
        return size * text.Sum(c => char.IsAsciiDigit(c) ? digit : ShapeBlend.LetterAdvance(c, weight));
    }

    protected override Size MeasureOverride(Size available) => new(WidthOf(Text, Weight, _size), Height);

    protected override void OnRender(DrawingContext draw)
    {
        double digit = Digit(Weight), x = 0, baseline = AlloText.Baseline(0, ActualHeight, _size), p = Math.Clamp((Now - _thumpAt) / ThumpMs, 0, 1);
        double thump = p >= 1 ? 1 : p < .5 ? Mix(1.22, .97, Bezier.EaseOut.At(p * 2)) : Mix(.97, 1, Bezier.EaseOut.At(p * 2 - 1));
        for (int i = 0; i < Text.Length; i++)
        {
            double own = ShapeBlend.LetterAdvance(Text[i], Weight), slot = char.IsAsciiDigit(Text[i]) ? digit : own;
            double scale = (_changed >> i & 1) != 0 ? thump : 1;
            var at = new Matrix(1, 0, 0, 1, x + (slot - own) / 2 * _size, baseline);
            if (scale != 1) at.ScaleAt(scale, scale, x + slot / 2 * _size, ActualHeight / 2);
            BigType.Letter(draw, Text[i], Weight, _size, at, Brushes.Black);
            x += slot * _size;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedPeer(this, AutomationControlType.Text);
}

// Letters at any weight between their cuts, for type big enough to notice the steps.
internal static class BigType
{
    public static void Letter(DrawingContext draw, char c, double weight, double size, Matrix at, Brush brush)
    {
        var shape = new StreamGeometry();
        ShapeBlend.WriteLetter(shape, c, weight, size);
        shape.Freeze();
        draw.PushTransform(new MatrixTransform(at));
        draw.DrawGeometry(brush, null, shape);
        draw.Pop();
    }

    // A word in the middle of a box, arriving letter by letter like MovingLine. ms: since it began.
    public static void Word(DrawingContext draw, string word, double ms, Rect room, double size, double tight, double rest, double perLetter, Brush brush)
    {
        Span<double> weights = stackalloc double[word.Length];
        double width = -tight;
        for (int i = 0; i < word.Length; i++)
        {
            weights[i] = MovingLine.WeightAt(ms - i * perLetter, rest);
            width += ShapeBlend.LetterAdvance(word[i], weights[i]) * size + tight;
        }
        double x = room.X + (room.Width - width) / 2, baseline = AlloText.Baseline(room.Y, room.Height, size);
        for (int i = 0; i < word.Length; i++)
        {
            Letter(draw, word[i], weights[i], size, new Matrix(1, 0, 0, 1, x, baseline), brush);
            x += ShapeBlend.LetterAdvance(word[i], weights[i]) * size + tight;
        }
    }
}

// A row of lines that fill up, each as long as its share.
public sealed class PomodoroLines : MotionElement
{
    private readonly double _gap;
    private readonly Brush _track;
    private (double Length, double Done)[] _parts = [];

    public PomodoroLines(double height, double gap, byte track) { Height = height; _gap = gap; _track = PodPill.Frozen(Color.FromArgb(track, 0, 0, 0)); }

    public IReadOnlyList<(double Length, double Done)> Parts => _parts;

    public void Apply(IEnumerable<(double Length, double Done)> parts)
    {
        var next = parts.ToArray();
        if (next.SequenceEqual(_parts)) return;
        _parts = next;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext draw)
    {
        double total = _parts.Sum(p => p.Length), room = ActualWidth - _gap * (_parts.Length - 1), radius = ActualHeight / 2, x = 0;
        if (total <= 0 || room <= 0) return;
        foreach (var (length, done) in _parts)
        {
            var line = new Rect(x, 0, room * length / total, ActualHeight);
            var round = new RectangleGeometry(line, radius, radius);
            draw.DrawGeometry(_track, null, round);
            if (done > 0)
            {
                draw.PushClip(round);
                draw.DrawRoundedRectangle(Brushes.Black, null, new Rect(x, 0, line.Width * Math.Min(1, done), ActualHeight), radius, radius);
                draw.Pop();
            }
            x += line.Width + _gap;
        }
    }
}

// The period's colour, draining to the left through a soft fade into white. When a period changes, the new colour sweeps in the same way.
public sealed class PomodoroBackdrop : MotionElement
{
    // The fade is 32 wide on the card, and most of the screen in full screen: there the digits carry the precision.
    public const double CardFade = 32, ScreenFadeShare = .7;
    private readonly bool _screen;
    private double _fraction, _drawnEdge;
    private Color _colour;
    private PomodoroMoment? _moment;

    public PomodoroBackdrop(bool screen) { _screen = screen; IsHitTestVisible = false; }

    public double Fraction => _fraction;
    public Color Colour => _colour;

    private double Fade => _screen ? ScreenFadeShare * ActualWidth : CardFade;

    // Where the solid part ends. The fade travels with it over the width and itself, so 1 is all colour and 0 is all white, with no jumps.
    public static double SolidEnd(double fraction, double width, double fade) => fraction * (width + fade) - fade;

    public void Apply(double fraction, Color colour, PomodoroMoment? moment)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        bool moves = moment != _moment && moment != null;
        // Half a pixel can't be seen, and the full screen asks 20 times a second.
        if (moment == _moment && colour == _colour && (fraction == _fraction || fraction > 0 && Math.Abs(SolidEnd(fraction, ActualWidth, Fade) - _drawnEdge) < .5 / Dpi)) return;
        (_fraction, _colour, _moment) = (fraction, colour, moment);
        if (moves) MoveUntil(moment!.At + PomodoroMoment.Length);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext draw)
    {
        double width = ActualWidth;
        if (width <= 0 || ActualHeight <= 0) return;
        var all = new Rect(0, 0, width, ActualHeight);
        double radius = _screen ? 0 : PodVisualSpec.CardCornerRadius, age = _moment?.Age ?? PomodoroMoment.Length;
        _drawnEdge = SolidEnd(_fraction, width, Fade);
        if (_fraction > 0 && age >= PomodoroMoment.TimeBack) draw.DrawRoundedRectangle(Brush(_colour, _drawnEdge, Fade, _screen), null, all, radius, radius);
        if (age >= PomodoroMoment.Length) return;
        double left = Math.Clamp((age - PomodoroMoment.TimeBack) / (PomodoroMoment.Length - PomodoroMoment.TimeBack), 0, 1);
        if (left > 0) draw.PushOpacity(1 - left);
        draw.DrawRoundedRectangle(Brush(_moment!.Colour, SolidEnd(Progress(age, 0, PomodoroMoment.SweepMs, Bezier.Out), width, Fade), Fade, _screen), null, all, radius, radius);
        if (left > 0) draw.Pop();
    }

    // Solid colour, then an eased fade to the same colour at zero alpha. Fading to the same colour (not Transparent) avoids a grey band, and the
    // curves have flat ends, so there's no visible line where the fade starts or stops. The wide one needs more stops.
    public static LinearGradientBrush Brush(Color colour, double solidEnd, double fade, bool wide)
    {
        int count = wide ? 32 : 12;
        var stops = new GradientStopCollection(count + 1);
        for (int i = 0; i <= count; i++)
        {
            double t = (double)i / count, eased = wide ? t * t * t * (t * (t * 6 - 15) + 10) : t * t * (3 - 2 * t);
            stops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(255 * (1 - eased)), colour.R, colour.G, colour.B), t));
        }
        var brush = new LinearGradientBrush(stops, new Point(solidEnd, 0), new Point(solidEnd + fade, 0)) { MappingMode = BrushMappingMode.Absolute };
        brush.Freeze();
        return brush;
    }
}

// The word of a changeover, and what it hides meanwhile.
public sealed class PomodoroWord : MotionElement
{
    private const double RestWeight = 700, PerLetter = 36, LeaveMs = 200, Rise = 10;
    private readonly double _size, _tight;
    private readonly FrameworkElement _hides;
    private PomodoroMoment? _moment;

    public PomodoroWord(double size, double tightEm, FrameworkElement hides)
    {
        (_size, _tight, _hides) = (size, tightEm * size, hides);
        IsHitTestVisible = false;
        _hides.RenderTransform = new TranslateTransform();
    }

    public string Shown => _moment is { } moment && moment.Age < PomodoroMoment.Length ? moment.Word : "";

    // null: whatever was playing stops. Returns whether a new word starts.
    public bool Play(PomodoroMoment? moment)
    {
        if (moment == _moment) return false;
        _moment = moment;
        InvalidateVisual();
        if (moment == null || moment.Age >= PomodoroMoment.Length)
        {
            _hides.BeginAnimation(OpacityProperty, null);
            _hides.BeginAnimation(IsHitTestVisibleProperty, null);
            _hides.RenderTransform.BeginAnimation(TranslateTransform.YProperty, null);
            return false;
        }
        // Everything else waits out of sight, and can't be pressed by accident.
        KeyTime At(double ms) => TimeSpan.FromMilliseconds(Math.Max(0, ms - moment.Age));
        var ease = new BezierEase(Bezier.Out);
        var fade = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop, KeyFrames =
            { new DiscreteDoubleKeyFrame(0, At(0)), new DiscreteDoubleKeyFrame(0, At(PomodoroMoment.TimeBack)), new EasingDoubleKeyFrame(1, At(PomodoroMoment.Length), ease) } };
        var rise = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop, KeyFrames =
            { new DiscreteDoubleKeyFrame(8, At(0)), new DiscreteDoubleKeyFrame(8, At(PomodoroMoment.TimeBack)), new EasingDoubleKeyFrame(0, At(PomodoroMoment.Length), ease) } };
        var press = new BooleanAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop, KeyFrames =
            { new DiscreteBooleanKeyFrame(false, At(0)), new DiscreteBooleanKeyFrame(true, At(PomodoroMoment.TimeBack)) } };
        _hides.BeginAnimation(OpacityProperty, fade);
        _hides.BeginAnimation(IsHitTestVisibleProperty, press);
        _hides.RenderTransform.BeginAnimation(TranslateTransform.YProperty, rise);
        MoveUntil(moment.At + PomodoroMoment.Length);
        return moment.Age < 100;
    }

    protected override void OnRender(DrawingContext draw)
    {
        if (_moment is not { } moment || moment.Age is < PomodoroMoment.WordAt or >= PomodoroMoment.WordLeaves + LeaveMs) return;
        double leaving = Math.Clamp((moment.Age - PomodoroMoment.WordLeaves) / LeaveMs, 0, 1);
        if (leaving > 0) { draw.PushOpacity(1 - leaving); draw.PushTransform(new TranslateTransform(0, -Rise * leaving)); }
        BigType.Word(draw, moment.Word, moment.Age - PomodoroMoment.WordAt, new Rect(0, 0, ActualWidth, ActualHeight), _size, _tight, RestWeight, PerLetter, Brushes.Black);
        if (leaving > 0) { draw.Pop(); draw.Pop(); }
    }
}

// Focus, Break or Rounds: scroll, drag, use the arrow keys, or press − and +, which repeat while they're held. The number gets heavier as it goes up.
public sealed class PomodoroPill : MotionElement
{
    public const double PillWidth = 84, End = 20;
    private const double TextSize = 10, HoldMs = 400, RepeatMs = 120;
    private readonly string _label;
    private readonly int _least, _most;
    private readonly Glide _fill = new();
    private readonly DispatcherTimer _hold = new();
    private Brush _soft = Brushes.Transparent;
    private int _wheel, _holding;
    private bool _dragging;

    public int Value { get; private set; }
    public double Share => (double)(Value - _least) / (_most - _least);
    public double NumberWeight => 450 + 400 * Share;

    public event Action<int>? Stepped; // up or down by one step
    public event Action<int>? Dragged; // the new value

    public PomodoroPill(string label, int least, int most, Color colour)
    {
        (_label, _least, _most, Value) = (label, least, most, least);
        _soft = PodPill.Frozen(PodPill.MixWith(colour, .3));
        Width = PillWidth; Height = PodPill.Height;
        Focusable = true;
        FocusVisualStyle = null;
        ToolTip = "Scroll or drag to change";
        AutomationProperties.SetName(this, label);
        _hold.Tick += (_, _) => { _hold.Interval = TimeSpan.FromMilliseconds(RepeatMs); Stepped?.Invoke(_holding); };
    }

    public void Apply(int value, bool move)
    {
        if (value == Value && _fill.To == Share) return;
        Value = value;
        _fill.Set(Share, Now, move && !_dragging && PodMotion.Morphs ? PodPill.FillMs : 0, Bezier.Out);
        MoveUntil(_fill.End);
        AutomationProperties.SetItemStatus(this, value.ToString(CultureInfo.InvariantCulture));
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        e.Handled = true;
        Scroll(e.Delta);
    }

    internal void Scroll(int delta)
    {
        if (Math.Sign(delta) != Math.Sign(_wheel)) _wheel = 0;
        _wheel += delta;
        for (; Math.Abs(_wheel) >= Mouse.MouseWheelDeltaForOneLine; _wheel -= Math.Sign(_wheel) * Mouse.MouseWheelDeltaForOneLine) Stepped?.Invoke(Math.Sign(_wheel));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int direction = e.Key switch { Key.Up or Key.Right => 1, Key.Down or Key.Left => -1, _ => 0 };
        if (direction == 0) return;
        Stepped?.Invoke(direction);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        e.Handled = true;
        CaptureMouse();
        Press(e.GetPosition(this).X);
    }

    internal void Press(double x)
    {
        _holding = x < End ? -1 : x > PillWidth - End ? 1 : 0;
        if (_holding == 0) { DragTo(x); return; }
        Stepped?.Invoke(_holding);
        _hold.Interval = TimeSpan.FromMilliseconds(HoldMs);
        _hold.Start();
    }

    internal void DragTo(double x)
    {
        _dragging = true;
        int to = (int)Math.Round(_least + (_most - _least) * Math.Clamp(x / PillWidth, 0, 1));
        if (to != Value) Dragged?.Invoke(to);
    }

    internal void Release()
    {
        _hold.Stop();
        (_dragging, _holding) = (false, 0);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        double x = e.GetPosition(this).X;
        Cursor = !_dragging && (x < End || x > PillWidth - End) ? Cursors.Hand : Cursors.SizeWE;
        if (_dragging && IsMouseCaptured) DragTo(x);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); e.Handled = true; Release(); }
    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); Release(); }

    protected override AutomationPeer OnCreateAutomationPeer() => new BarPeer(this, () => (Value, _most, true), v => Dragged?.Invoke((int)Math.Round(v)));

    protected override void OnRender(DrawingContext draw)
    {
        double height = PodPill.Height;
        draw.DrawRoundedRectangle(PodPill.Track, null, new Rect(0, 0, PillWidth, height), PodPill.Radius, PodPill.Radius);
        draw.DrawRoundedRectangle(_soft, null, new Rect(0, 0, Math.Clamp(_fill.At(Now) * PillWidth, End, PillWidth), height), PodPill.Radius, PodPill.Radius);
        Symbol(draw, MaterialSymbols.Remove, End / 2);
        Symbol(draw, MaterialSymbols.Add, PillWidth - End / 2);
        string number = Value.ToString(CultureInfo.InvariantCulture);
        var label = AlloText.Line(_label + " ", 500, TextSize, Brushes.Black, Dpi);
        double text = label.WidthIncludingTrailingWhitespace, width = text + AlloText.NumberWidth(number, NumberWeight, TextSize);
        double x = (PillWidth - width) / 2, baseline = AlloText.Baseline(0, height, TextSize);
        draw.DrawText(label, new Point(x, baseline - label.Baseline));
        AlloText.Number(draw, number, NumberWeight, TextSize, new Point(x + text, baseline), Brushes.Black, Dpi);
    }

    private static void Symbol(DrawingContext draw, Geometry symbol, double x)
    {
        const double size = 12;
        draw.PushTransform(new MatrixTransform(size / 960, 0, 0, size / 960, x - size / 2, PodPill.Height / 2 + size / 2));
        draw.DrawGeometry(Brushes.Black, null, symbol);
        draw.Pop();
    }
}
