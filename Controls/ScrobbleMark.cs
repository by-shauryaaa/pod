using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Modules.Scrobbler;
using static AgyPet.Controls.Keyframes;

namespace AgyPet.Controls;

// Scrobbling on the artwork (docs/music-redesign-plan.md): a small black pill with a donut that fills until the song counts, and the time that's
// left. Once it's sent, a tick and "Scrobbled", and after four seconds only the tick. Pointing at it says more.
public sealed class ScrobbleMark : MotionElement
{
    public const double PillHeight = 19, Inset = 6;
    private const double IconSize = 11, Line = 2.6, Left = 4, Right = 7, Gap = 4, WidthMs = 300, TickMs = 520;
    private static readonly Bezier Stretch = new(.3, 1.25, .5, 1);

    private readonly Glide _width = new();
    private readonly MovingLine _words = new();
    private Brush _colour = Brushes.White;
    private Color _surface;
    private double _tickAt = double.NegativeInfinity;
    private bool _over;

    public ScrobbleNow? State { get; private set; }
    public string Words => _words.Text;
    public bool IsTiny => State is { Stage: ScrobbleStage.Sent, Settled: true } && !_over;
    public event Action? ProfilePressed, SignInPressed;

    public ScrobbleMark()
    {
        Height = PillHeight;
        HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(Inset);
        Visibility = Visibility.Collapsed;
    }

    public void Apply(ScrobbleNow? state, Color surface, bool move)
    {
        move &= State != null;
        bool changed = State != null && state != null && state.Stage != State.Stage;
        State = state;
        Visibility = state == null ? Visibility.Collapsed : Visibility.Visible;
        if (state == null) { _over = false; return; }
        if (surface != _surface || _colour == Brushes.White) _colour = PodPill.Frozen(_surface = surface);
        if (changed && move && state.Stage == ScrobbleStage.Sent && PodMotion.Decorative) _tickAt = Now;
        Cursor = state.Stage is ScrobbleStage.Sent or ScrobbleStage.Skipped or ScrobbleStage.SignIn ? Cursors.Hand : null;
        Say(changed && move, move);
    }

    private void Say(bool wave, bool move)
    {
        if (State is not { } s) return;
        string left = MusicCardView.Format(TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, s.Left.TotalSeconds))));
        string words = s.Stage switch
        {
            ScrobbleStage.Counting => _over ? "Scrobbles in " + left : left,
            ScrobbleStage.Sent => IsTiny ? "" : "Scrobbled",
            ScrobbleStage.Offline => "Offline, will retry",
            ScrobbleStage.Skipped => "Skipped by Last.fm",
            _ => "Sign in to Last.fm"
        };
        double now = Now;
        _words.Set(words, s.Stage == ScrobbleStage.Sent ? 700 : 600, wave && PodMotion.Decorative, now);
        double width = Left + IconSize + (words.Length == 0 ? Left : Gap + WordsWidth(words, s.Stage) + Right);
        _width.Set(width, now, move && PodMotion.Morphs ? WidthMs : 0, Stretch);
        Width = Math.Max(width, _width.At(now)); // Room to be pressed; the pill itself is drawn at the moving width.
        AutomationProperties.SetName(this, s.Stage switch { ScrobbleStage.Counting => "Scrobbles in " + left, ScrobbleStage.Sent => "Scrobbled", _ => words });
        MoveUntil(Math.Max(_width.End, Math.Max(_words.End, _tickAt + TickMs)));
    }

    // The countdown takes the same room every second.
    private double WordsWidth(string words, ScrobbleStage stage) =>
        Math.Ceiling(stage == ScrobbleStage.Counting ? AlloText.NumberWidth(words, 600, PodPill.TextSize) : _words.Width(PodPill.TextSize, Dpi));

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new NamedPeer(this, System.Windows.Automation.Peers.AutomationControlType.Text);
    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); PointAt(true); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); PointAt(false); }
    internal void PointAt(bool over) { _over = over; Say(false, true); }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { base.OnMouseLeftButtonDown(e); e.Handled = true; }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); e.Handled = true; Press(); }

    internal void Press()
    {
        if (State?.Stage is ScrobbleStage.Sent or ScrobbleStage.Skipped) ProfilePressed?.Invoke();
        else if (State?.Stage == ScrobbleStage.SignIn) SignInPressed?.Invoke();
    }

    protected override void OnRender(DrawingContext draw)
    {
        if (State is not { } s) return;
        double now = Now, width = Math.Max(PillHeight, _width.At(now)), middle = PillHeight / 2;
        var pill = new Rect(0, 0, width, PillHeight);
        draw.DrawRoundedRectangle(Brushes.Black, null, pill, middle, middle);
        draw.PushClip(new RectangleGeometry(pill, middle, middle));
        var centre = new Point(Left + IconSize / 2, middle);
        if (s.Stage == ScrobbleStage.Counting) Donut(draw, centre, s.Part);
        else if (s.Stage == ScrobbleStage.Sent)
        {
            double p = Math.Clamp((now - _tickAt) / TickMs, 0, 1), eased = Bezier.EaseInOut.At(p);
            Icon(draw, SystemShapes.Check, Value(eased, [0, 100, .5, 700, 1, 600]), 1, 13, centre, _colour, Value(eased, [0, .4, .5, 1.35, 1, 1]));
        }
        else Icon(draw, s.Stage == ScrobbleStage.Offline ? SystemShapes.Refresh : SystemShapes.Error, 600, 1, IconSize, centre, _colour);

        var room = new Rect(Left + IconSize + Gap, (PillHeight - PodPill.LineHeight) / 2, Math.Max(0, width - Left - IconSize - Gap - 2), PodPill.LineHeight);
        if (s.Stage == ScrobbleStage.Counting)
            AlloText.Number(draw, _words.Text, 600, PodPill.TextSize, new Point(room.X, AlloText.Baseline(room.Y, room.Height, PodPill.TextSize)), _colour, Dpi);
        else _words.Draw(draw, room, PodPill.TextSize, _colour, now, Dpi);
        draw.Pop();
    }

    private void Donut(DrawingContext draw, Point centre, double part)
    {
        const double radius = 4;
        draw.PushOpacity(.3);
        draw.DrawEllipse(null, Pen(), centre, radius, radius);
        draw.Pop();
        double degrees = Math.Clamp(part, 0, 1) * 360;
        if (degrees >= 359.5) draw.DrawEllipse(null, Pen(), centre, radius, radius);
        else if (degrees > .5) draw.DrawGeometry(null, Pen(), RingGeometry.Arc(centre, radius, 0, degrees));
    }

    private Pen Pen() => Frozen(new Pen(_colour, Line));
}
