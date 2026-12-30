using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AgyPet.Controls;

// A number that glides to where it's told.
internal sealed class Glide
{
    private double _from, _start = double.NegativeInfinity, _ms = 1;
    private Bezier _ease = Bezier.Linear;
    public double To { get; private set; }
    public double End => _start + _ms;

    // ms 0 jumps. From wherever it is now, so a glide can be changed halfway.
    public void Set(double to, double now, double ms, Bezier ease)
    {
        if (to == To && ms > 0) return;
        (_from, To, _start, _ms, _ease) = (At(now), to, ms > 0 ? now : double.NegativeInfinity, Math.Max(ms, 1), ease);
    }

    public double At(double now) => now >= End ? To : Keyframes.Mix(_from, To, Keyframes.Progress(now, _start, _ms, _ease));
}

// A control that draws itself and moves. It asks for frames only while something moves and it can be seen.
public abstract class MotionElement : FrameworkElement
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    internal static Func<double> Time { get; set; } = () => Clock.Elapsed.TotalMilliseconds;
    private double _until;
    private bool _listening;

    protected MotionElement() => IsVisibleChanged += (_, _) => Listen();

    protected static double Now => Time();
    protected double Dpi => VisualTreeHelper.GetDpi(this).PixelsPerDip;
    // Whether it's asking for frames, which costs power.
    internal bool IsDrawing => _listening;

    // Draw every frame until then.
    protected void MoveUntil(double until)
    {
        if (until > _until) _until = until;
        InvalidateVisual();
        Listen();
    }

    private void Listen()
    {
        if (_listening || !IsVisible || Now >= _until) return;
        _listening = true;
        CompositionTarget.Rendering += Frame;
    }

    private void Frame(object? sender, EventArgs e)
    {
        InvalidateVisual();
        if (Now < _until && IsVisible) return;
        CompositionTarget.Rendering -= Frame;
        _listening = false;
    }

    private protected static void Icon(DrawingContext draw, int icon, double weight, double fill, double size, Point centre, Brush brush, double scale = 1)
    {
        if (scale <= 0) return;
        var shape = new StreamGeometry();
        ShapeBlend.WriteIcon(shape, icon, weight, fill, size * scale);
        shape.Freeze();
        draw.PushTransform(new TranslateTransform(centre.X, centre.Y));
        draw.DrawGeometry(brush, null, shape);
        draw.Pop();
    }

    private protected static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }
}

// The Heavy bar and the volume pill, for screen readers.
internal sealed class BarPeer(FrameworkElement owner, Func<(double Value, double Max, bool CanSet)> read, Action<double> set) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
{
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
    protected override string GetClassNameCore() => Owner.GetType().Name;
    public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
    public double Value => read().Value;
    public double Maximum => read().Max;
    public double Minimum => 0;
    public double SmallChange => read().Max / 50;
    public double LargeChange => read().Max / 20;
    public bool IsReadOnly => !read().CanSet;
    public void SetValue(double value)
    {
        if (IsReadOnly) throw new InvalidOperationException();
        set(Math.Clamp(value, 0, Maximum));
    }
}

// Something drawn that a screen reader should still read out by its name.
internal sealed class NamedPeer(FrameworkElement owner, AutomationControlType type) : FrameworkElementAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() => type;
    protected override string GetClassNameCore() => Owner.GetType().Name;
}

// A CSS curve for WPF's own animations. It can overshoot.
internal sealed class BezierEase : EasingFunctionBase
{
    private Bezier _curve;
    public BezierEase() => EasingMode = EasingMode.EaseIn; // Used as it is, not mirrored.
    public BezierEase(Bezier curve) : this() => _curve = curve;
    protected override double EaseInCore(double t) => _curve.At(t);
    protected override Freezable CreateInstanceCore() => new BezierEase(_curve);
    protected override void CloneCore(Freezable from) { base.CloneCore(from); _curve = ((BezierEase)from)._curve; }
    protected override void GetAsFrozenCore(Freezable from) { base.GetAsFrozenCore(from); _curve = ((BezierEase)from)._curve; }
    protected override void CloneCurrentValueCore(Freezable from) { base.CloneCurrentValueCore(from); _curve = ((BezierEase)from)._curve; }
    protected override void GetCurrentValueAsFrozenCore(Freezable from) { base.GetCurrentValueAsFrozenCore(from); _curve = ((BezierEase)from)._curve; }
}
