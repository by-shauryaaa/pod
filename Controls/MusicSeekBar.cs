using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;

namespace AgyPet.Controls;

// The player bar, "Heavy" (docs/music-redesign-plan.md): 184 × 16, the time played, a line, and the time left. The played part is a thick black
// line, the rest a thin one, and the weight of the two times moves across with the song. Dragging seeks when it's let go.
public sealed class MusicSeekBar : MotionElement
{
    public const double BarWidth = 184, BarHeight = 16, TextSize = 10, Gap = 5, Thin = 2;
    public const double Playing = 9, Hovered = 13, Dragged = 16, Paused = 5;
    private const double ThickMs = 220, GlideMs = 220;

    private readonly Glide _thick = new(), _place = new();
    private TimeSpan _position, _duration;
    private bool _known, _canSeek, _paused;
    private double? _dragging, _committed;
    private double _committedAt;

    // Where the bar is: the pointer while dragging, else the song.
    public double Fraction => _dragging ?? _committed ?? SongFraction;
    private double SongFraction => _known ? Math.Clamp(_position / _duration, 0, 1) : 0;
    public bool IsDragging => _dragging != null;
    public bool CanSeek => _canSeek;
    public bool ShowsTimes => _known;
    public double Thickness => _thick.To;
    public string Played => _known ? Clock(_duration * Fraction) : "";
    public string Left => _known ? "-" + Clock(_duration - Floor(_duration * Fraction)) : "";
    public static double PlayedWeight(double fraction) => 300 + 600 * fraction;
    public static double LeftWeight(double fraction) => 900 - 600 * fraction;
    public event Action<double>? SeekCommitted;

    public MusicSeekBar()
    {
        Width = BarWidth;
        Height = BarHeight;
        Focusable = true;
        AutomationProperties.SetName(this, "Seek");
        _thick.Set(Playing, Now, 0, Bezier.Linear);
        IsVisibleChanged += (_, _) => { if (!IsVisible) CancelDrag(); };
    }

    private static bool Long(TimeSpan time) => time.TotalHours >= 1;
    private static TimeSpan Floor(TimeSpan time) => TimeSpan.FromSeconds(Math.Floor(time.TotalSeconds + 1e-6));
    private static string Clock(TimeSpan time)
    {
        time = Floor(time < TimeSpan.Zero ? TimeSpan.Zero : time);
        return time.ToString(Long(time) ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
    }

    private double PlayedRoom => Long(_duration) ? 40 : 25;
    private double LeftRoom => PlayedRoom + 4;
    private double RunLeft => _known ? PlayedRoom + Gap : 0;
    private double RunWidth => _known ? BarWidth - PlayedRoom - LeftRoom - 2 * Gap : BarWidth;

    // duration null: the app doesn't say how long it is. move false: it's being shown for the first time.
    public void Apply(TimeSpan position, TimeSpan? duration, bool canSeek, bool paused, bool move)
    {
        double before = Fraction;
        bool known = duration is { Ticks: > 0 };
        move &= known && _known;
        _position = position; _duration = duration ?? TimeSpan.Zero; _known = known; _paused = paused;
        _canSeek = canSeek && known;
        if (!_canSeek) CancelDrag();
        Cursor = _canSeek ? Cursors.Hand : null;
        // The app takes a moment to follow a seek; until then the bar stays where it was let go.
        if (_committed is { } held && (Math.Abs(SongFraction - held) <= .02 || Now - _committedAt >= 2000)) _committed = null;
        Place(before, move);
        Thicken(move);
        AutomationProperties.SetName(this, known ? "Seek" : "Seek, length unknown");
        AutomationProperties.SetItemStatus(this, known ? $"{Played} of {Clock(_duration)}" : "");
        InvalidateVisual();
    }

    // Playing moves it bit by bit, which needs no animation. A new song or a seek does.
    private void Place(double before, bool move)
    {
        double to = Fraction;
        bool jump = !move || _dragging != null || !PodMotion.Morphs || Math.Abs(to - before) * RunWidth < 2.5 && Now >= _place.End;
        _place.Set(to, Now, jump ? 0 : GlideMs, Bezier.Out);
        if (!jump) MoveUntil(_place.End);
    }

    private void Thicken(bool move = true)
    {
        double to = _dragging != null ? Dragged : IsMouseOver && _canSeek ? Hovered : _paused ? Paused : Playing;
        if (to == _thick.To) return;
        _thick.Set(to, Now, move && PodMotion.Morphs ? ThickMs : 0, Bezier.Spring);
        MoveUntil(_thick.End);
    }

    private double FractionAt(Point point) => Math.Clamp((point.X - RunLeft) / RunWidth, 0, 1);

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); Thicken(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Thicken(); }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        e.Handled = true;
        if (!_canSeek) return;
        CaptureMouse();
        Preview(FractionAt(e.GetPosition(this)));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging != null) Preview(FractionAt(e.GetPosition(this)));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        e.Handled = true;
        if (_dragging is not { } fraction) return;
        _dragging = null;
        ReleaseMouseCapture();
        Commit(fraction);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); CancelDrag(); }

    // Both times follow the pointer.
    internal void Preview(double fraction)
    {
        _dragging = fraction;
        _place.Set(fraction, Now, 0, Bezier.Linear);
        Thicken();
        InvalidateVisual();
    }

    private void CancelDrag()
    {
        if (_dragging == null) return;
        double before = Fraction;
        _dragging = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Place(before, true);
        Thicken();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double step = e.Key switch { Key.Left => -.05, Key.Right => .05, _ => 0 };
        if (step == 0 || !_canSeek) return;
        e.Handled = true;
        Commit(Math.Clamp(Fraction + step, 0, 1));
    }

    private void Commit(double fraction)
    {
        double before = _place.At(Now);
        _committed = fraction;
        _committedAt = Now;
        Place(before, true);
        Thicken();
        InvalidateVisual();
        SeekCommitted?.Invoke(fraction);
    }

    protected override AutomationPeer OnCreateAutomationPeer() =>
        new BarPeer(this, () => (_duration.TotalSeconds * Fraction, _duration.TotalSeconds, _canSeek), v => Commit(_known ? v / _duration.TotalSeconds : 0));

    protected override void OnRender(DrawingContext draw)
    {
        draw.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, BarWidth, BarHeight)); // So all of it can be pressed.
        double now = Now, middle = BarHeight / 2;
        draw.DrawRoundedRectangle(Brushes.Black, null, new Rect(RunLeft, middle - Thin / 2, RunWidth, Thin), Thin / 2, Thin / 2);
        if (!_known) return;

        double place = _place.At(now), thick = Math.Max(Thin, _thick.At(now)), baseline = AlloText.Baseline(1.5, PodPill.LineHeight, TextSize);
        draw.DrawRoundedRectangle(Brushes.Black, null, new Rect(RunLeft, middle - thick / 2, Math.Max(thick, place * RunWidth), thick), thick / 2, thick / 2);
        AlloText.Number(draw, Played, PlayedWeight(place), TextSize, new Point(0, baseline), Brushes.Black, Dpi);
        double width = AlloText.NumberWidth(Left, LeftWeight(place), TextSize);
        AlloText.Number(draw, Left, LeftWeight(place), TextSize, new Point(BarWidth - width, baseline), Brushes.Black, Dpi);
    }
}
