using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Native;
using static AgyPet.Controls.Keyframes;

namespace AgyPet.Controls;

// Volume boost for the output in use: 0 is off, then Low, Medium and High. Problem says why it can't work right now.
public sealed record MusicBoost(int Level, string? Problem = null)
{
    public static string Name(int level) => level switch { 1 => "Low", 2 => "Medium", 3 => "High", _ => "Off" };
}

// The volume pill (docs/music-redesign-plan.md): the output's icon, the volume, and boost past 100%. Scrolling changes the volume 2 points a
// notch; dragging changes it from where it is; a click does nothing. 100% is a firm stop: only a fresh push up after a pause turns boost on,
// one level per push. Down has no stops.
public sealed class MusicVolumePill : MotionElement
{
    public const int PointsPerNotch = 2;
    public const double PushPause = 300, DragStart = 3;
    private const double SquashMs = 260, ShakeMs = 280, IconMs = 320, DeepMs = 240, BoltMs = 250;
    private const double NumberLeft = 22, NumberWidth = 31, BoltLeft = 157, BoltCentre = 168.5;

    private readonly Glide _fill = new(), _deep = new(), _bolt = new();
    private readonly MovingLine _words = new();
    private Brush _soft = PodPill.Track, _onBlack = Brushes.White;
    private double _squashAt = double.NegativeInfinity, _shakeAt = double.NegativeInfinity, _iconAt = double.NegativeInfinity;
    private bool _squashUp, _fresh = true, _dragging, _pressedBolt;
    private double _lastPush = double.NegativeInfinity, _dragFrom;
    private int _wheel, _dragVolume, _dragSent;

    public OutputVolume? Volume { get; private set; }
    public OutputKind Kind { get; private set; }
    public MusicBoost? Boost { get; private set; }
    public bool IsMuted => Volume?.Muted == true;
    public bool IsFull => Volume is { Percent: >= 100, Muted: false };
    // A muted pill is an empty pill.
    public int ShownLevel => IsMuted || Boost is not { Problem: null } ? 0 : Boost.Level;
    public bool ShowsBolt => IsFull && Boost != null;
    public string PercentText => Volume == null ? "" : Volume.Percent.ToString(CultureInfo.InvariantCulture) + "%";
    public string Words => _words.Text;
    public double FillShare => _fill.To;
    public double BlackShare => _deep.To;
    public double NumberWeight => ShownLevel > 0 ? 600 + 100 * ShownLevel : IsMuted ? 300 : 300 + 5 * (Volume?.Percent ?? 0);
    public double IconWeight => IsMuted ? 150 : 150 + 5.5 * (Volume?.Percent ?? 0);
    public bool IsDragging => _dragging;

    public event Action<int>? VolumeChangeRequested; // points up or down
    public event Action<int>? VolumeDragged;         // the new volume
    public event Action<int>? BoostLevelRequested;
    public event Action? BoostPressed;

    public MusicVolumePill()
    {
        Width = PodPill.Width; Height = PodPill.Height;
        Focusable = true;
        Cursor = Cursors.SizeWE;
        ToolTip = "Scroll or drag to change the volume";
        AutomationProperties.SetName(this, "Volume");
    }

    public void Apply(OutputVolume? volume, OutputKind kind, MusicBoost? boost, string? news, Color surface, bool move)
    {
        move &= Volume != null;
        bool swapped = move && (kind != Kind || volume?.Muted != Volume?.Muted);
        int before = ShownLevel;
        Volume = volume; Kind = kind; Boost = boost;
        Visibility = volume == null ? Visibility.Collapsed : Visibility.Visible;
        if (volume == null) { Release(); return; }
        _soft = PodPill.Soft(surface); _onBlack = PodPill.Frozen(surface);

        double now = Now;
        bool glide = move && PodMotion.Morphs;
        _fill.Set(volume.Muted ? 0 : volume.Percent / 100.0, now, glide && !_dragging ? PodPill.FillMs : 0, Bezier.Out);
        _deep.Set(ShownLevel / 3.0, now, glide ? DeepMs : 0, Bezier.Out);
        _bolt.Set(ShowsBolt ? 1 : 0, now, glide ? BoltMs : 0, Bezier.Spring);
        if (swapped && PodMotion.Decorative) _iconAt = now;
        if (move && ShownLevel > 0 && ShownLevel != before && PodMotion.Decorative) _shakeAt = now;
        string words = news ?? (volume.Muted ? "" : boost is { Level: > 0 } on ? on.Problem ?? MusicBoost.Name(on.Level) + " boost" : "");
        _words.Set(words, news != null || boost?.Problem != null ? 600 : ShownLevel switch { 1 => 500, 2 => 700, 3 => 900, _ => 600 }, move && PodMotion.Decorative, now);
        MoveUntil(Math.Max(Math.Max(_fill.End, _deep.End), Math.Max(Math.Max(_bolt.End, _words.End), Math.Max(_iconAt + IconMs, _shakeAt + ShakeMs))));
        AutomationProperties.SetItemStatus(this, (volume.Muted ? "Muted" : PercentText) + (words.Length > 0 ? ", " + words : ""));
    }

    // --- Changing it ---

    // One notch or key press. 100% stops it, and boost needs a push of its own.
    internal void Push(int direction)
    {
        if (Volume is not { } volume) return;
        if (direction > 0 && IsFull)
        {
            if (Boost is { Level: < 3 } boost && _fresh) BoostLevelRequested?.Invoke(boost.Level + 1);
            else Squash(true);
            _fresh = false;
            return;
        }
        if (direction < 0 && IsFull && Boost is { Level: > 0 } on) { BoostLevelRequested?.Invoke(on.Level - 1); return; }
        int to = Math.Clamp(volume.Percent + direction * PointsPerNotch, 0, 100);
        if (to == volume.Percent && !(volume.Muted && direction > 0)) { Squash(direction > 0); return; }
        if (to == 100) _fresh = false;
        VolumeChangeRequested?.Invoke(direction * PointsPerNotch);
    }

    // Any scrolling at all, even part of a notch, keeps one push going.
    private void Pushing(bool held = false)
    {
        double now = Now;
        if (!held && now - _lastPush >= PushPause) _fresh = true;
        _lastPush = now;
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        e.Handled = true;
        Scroll(e.Delta);
    }

    internal void Scroll(int delta)
    {
        Pushing();
        if (Math.Sign(delta) != Math.Sign(_wheel)) _wheel = 0;
        _wheel += delta;
        int notches = _wheel / Mouse.MouseWheelDeltaForOneLine;
        _wheel -= notches * Mouse.MouseWheelDeltaForOneLine;
        for (int i = 0; i < Math.Abs(notches); i++) Push(Math.Sign(notches));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int direction = e.Key switch { Key.Up or Key.Right => 1, Key.Down or Key.Left => -1, _ => 0 };
        if (direction != 0) { Pushing(held: e.IsRepeat); Push(direction); }
        else if (e.Key is Key.Space or Key.Enter && ShowsBolt && !e.IsRepeat) BoostPressed?.Invoke();
        else return;
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        e.Handled = true;
        CaptureMouse();
        Press(e.GetPosition(this).X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        double x = e.GetPosition(this).X;
        Cursor = ShowsBolt && x >= BoltLeft && !_dragging ? Cursors.Hand : Cursors.SizeWE;
        if (IsMouseCaptured) DragTo(x);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        e.Handled = true;
        bool bolt = _pressedBolt && !_dragging && ShowsBolt && e.GetPosition(this).X is >= BoltLeft and <= PodPill.Width;
        Release();
        if (bolt) BoostPressed?.Invoke();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); Release(); }

    internal void Press(double x)
    {
        (_dragFrom, _dragVolume, _dragSent, _dragging) = (x, Volume?.Percent ?? 0, Volume?.Percent ?? 0, false);
        _pressedBolt = ShowsBolt && x >= BoltLeft;
    }

    // From where the volume was, so pressing it somewhere can't make it jump.
    internal void DragTo(double x)
    {
        if (Volume == null) return;
        double moved = x - _dragFrom;
        if (!_dragging && Math.Abs(moved) < DragStart) return;
        _dragging = true;
        int to = Math.Clamp(_dragVolume + (int)Math.Round(moved / PodPill.Width * 100), 0, 100);
        if (to == _dragSent) return;
        _dragSent = to;
        if (to == 100) (_fresh, _lastPush) = (false, Now);
        VolumeDragged?.Invoke(to);
    }

    internal void Release()
    {
        _dragging = _pressedBolt = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    private void Squash(bool up)
    {
        if (!PodMotion.Decorative) return;
        (_squashAt, _squashUp) = (Now, up);
        MoveUntil(_squashAt + SquashMs);
    }

    // --- Drawing ---

    protected override AutomationPeer OnCreateAutomationPeer() =>
        new BarPeer(this, () => (Volume?.Percent ?? 0, 100, Volume != null), v => VolumeDragged?.Invoke((int)Math.Round(v)));

    protected override void OnRender(DrawingContext draw)
    {
        if (Volume == null) return;
        double now = Now, dpi = Dpi;
        var move = Matrix.Identity;
        double squash = Math.Clamp((now - _squashAt) / SquashMs, 0, 1), shake = Math.Clamp((now - _shakeAt) / ShakeMs, 0, 1);
        if (squash < 1)
        {
            double p = squash < .5 ? Bezier.EaseOut.At(squash * 2) : 1 - Bezier.EaseOut.At(squash * 2 - 1);
            move.ScaleAt(1 + .025 * p, 1 - .1 * p, PodPill.Width / 2, PodPill.Height / 2);
            move.Translate(_squashUp ? 2 * p : -2 * p, 0);
        }
        if (shake < 1) move.Translate(Value(shake, [0, 0, .2, -1, .4, 1, .6, -.7, .8, .7, 1, 0]) * (.5 + ShownLevel * .5), 0);
        if (!move.IsIdentity) draw.PushTransform(new MatrixTransform(move));

        var whole = new Rect(0, 0, PodPill.Width, PodPill.Height);
        draw.DrawRoundedRectangle(PodPill.Track, null, whole, PodPill.Radius, PodPill.Radius);
        PodPill.Fill(draw, _soft, _fill.At(now));
        Content(draw, Brushes.Black, now, dpi);
        double deep = Math.Clamp(_deep.At(now), 0, 1);
        if (deep > 0)
        {
            var black = new RectangleGeometry(new Rect(0, 0, PodPill.Width * deep, PodPill.Height), PodPill.Radius, PodPill.Radius);
            draw.DrawGeometry(Brushes.Black, null, black);
            draw.PushClip(black);
            Content(draw, _onBlack, now, dpi);
            draw.Pop();
        }
        if (!move.IsIdentity) draw.Pop();
    }

    // Drawn once in black, and again in the card's colour where boost has filled the pill.
    private void Content(DrawingContext draw, Brush brush, double now, double dpi)
    {
        double pop = Math.Clamp((now - _iconAt) / IconMs, 0, 1), middle = PodPill.Height / 2;
        OutputIcons.Draw(draw, Kind, IsMuted, IconWeight, PodPill.IconSize, new Point(12, middle), brush, pop < 1 ? Value(Bezier.EaseOut.At(pop), [0, .2, .6, 1.25, 1, 1]) : 1);
        var words = PodPill.Words(NumberLeft, NumberLeft + NumberWidth);
        AlloText.Number(draw, PercentText, NumberWeight, PodPill.TextSize, new Point(NumberLeft, AlloText.Baseline(words.Y, words.Height, PodPill.TextSize)), brush, dpi);
        double bolt = Math.Max(0, _bolt.At(now));
        if (bolt > 0) Icon(draw, SystemShapes.Bolt, ShownLevel > 0 ? 300 + 133 * ShownLevel : 200, ShownLevel > 0 ? 1 : 0, 13, new Point(BoltCentre, middle), brush, bolt);
        _words.Draw(draw, PodPill.Words(NumberLeft + NumberWidth + 4, ShowsBolt ? BoltLeft - 4 : PodPill.Width - 8), PodPill.TextSize, brush, now, dpi, centred: true);
    }
}
