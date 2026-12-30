using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static AgyPet.Controls.Keyframes;

namespace AgyPet.Controls;

// Something that can make an entrance. What it shows tells whether it's new.
internal interface IArrives
{
    object What { get; }
    void Arrive(double after);
}

// An icon that arrives like the first letter of its line: thin and hollow, then heavy, then as it always looks. A few also turn into place.
public sealed class MovingIcon : MotionElement, IArrives
{
    private const double Rest = 400, Peak = 700, FillMs = 260, TurnMs = 700, LeanMs = 450, HoverMs = 120, WeighMs = 180;
    private readonly int _icon;
    private readonly double _size;
    private readonly Brush _brush;
    private readonly Glide _pointedAt = new(), _rest = new();
    private double _start = double.NegativeInfinity;

    // icon: one of SystemShapes.
    public MovingIcon(int icon, double size, Brush? brush = null)
    {
        (_icon, _size, _brush) = (icon, size, brush ?? Brushes.Black);
        _rest.Set(Rest, 0, 0, Bezier.Linear);
        Width = Height = size;
        HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
    }

    object IArrives.What => _icon;
    public int Shown => _icon;

    public void Arrive(double after)
    {
        if (!PodMotion.Decorative) return;
        _start = Now + after;
        MoveUntil(_start + TurnMs);
    }

    // Heavier while the pointer is on its button.
    public MovingIcon Follow(Button button)
    {
        button.MouseEnter += (_, _) => Point(true);
        button.MouseLeave += (_, _) => Point(false);
        return this;
    }

    public void Point(bool on)
    {
        _pointedAt.Set(on ? 1 : 0, Now, PodMotion.Decorative ? HoverMs : 0, Bezier.EaseOut);
        MoveUntil(_pointedAt.End);
    }

    public double Weight => _rest.To;

    // For an icon whose weight says something, like how much time is left.
    public void Weigh(double weight, bool glide)
    {
        weight = Math.Round(weight);
        if (weight == _rest.To) return;
        _rest.Set(weight, Now, glide && PodMotion.Decorative ? WeighMs : 0, Bezier.EaseInOut);
        MoveUntil(_rest.End);
    }

    // How it looks this long after it began to arrive. Turn is in degrees.
    internal static (double Weight, double Fill, double Turn) At(int icon, double ms, double rest = Rest) => ms >= TurnMs ? (rest, 1, 0) :
        (MovingLine.WeightAt(ms, rest, Peak), Math.Clamp(ms / FillMs, 0, 1), icon switch
        {
            SystemShapes.Refresh => -360 * (1 - Bezier.Out.At(ms / TurnMs)),
            SystemShapes.Settings => -120 * (1 - Bezier.Out.At(ms / TurnMs)),
            SystemShapes.Hearing => 26 * (1 - Bezier.Spring.At(ms / LeanMs)),
            _ => 0
        });

    protected override void OnRender(DrawingContext draw)
    {
        double now = Now;
        var (weight, fill, turn) = At(_icon, now - _start, _rest.At(now));
        var centre = new Point(_size / 2, _size / 2);
        if (turn != 0) draw.PushTransform(new RotateTransform(turn, centre.X, centre.Y));
        Icon(draw, _icon, Math.Min(Peak, weight + (Peak - Rest) * _pointedAt.At(now)), fill, _size, centre, _brush);
        if (turn != 0) draw.Pop();
    }
}
