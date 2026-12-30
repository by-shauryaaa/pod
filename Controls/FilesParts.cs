using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AgyPet.Modules.Files;
using static AgyPet.Controls.Keyframes;

namespace AgyPet.Controls;

// The parts the Files card, its small circle and its drawer card share (docs/files-redesign-plan.md).

// Something you can drag out of the pod. It's a button, so a press never drags the pod itself.
public class DragButton : Button
{
    private static readonly BezierEase Spring = new(Bezier.Spring);
    internal static readonly Bezier Bounce = new(.3, 1.45, .5, 1);
    private const double TossMs = 460;
    private readonly RotateTransform _tilt = new(), _turn = new();
    private readonly ScaleTransform _shrink = new();
    private readonly TranslateTransform _slide = new();
    private Point? _pressedAt;

    // Whether pointing at it tips it over a little: it's loose, so take it.
    public bool Tilts { get; set; }
    public event Action? DragRequested;

    public DragButton()
    {
        Padding = new Thickness(0); Cursor = Cursors.Hand; Focusable = false;
        RenderTransformOrigin = new Point(.5, .5);
        RenderTransform = new TransformGroup { Children = { _shrink, _tilt, _turn, _slide } };
        var border = new FrameworkElementFactory(typeof(Border)); border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
        MouseEnter += (_, _) => Tilt(Tilts);
        MouseLeave += (_, _) => Tilt(false);
    }

    private void Tilt(bool on)
    {
        if (!PodMotion.Decorative) on = false;
        DoubleAnimation To(double value) => new(value, TimeSpan.FromMilliseconds(PodMotion.Decorative ? 200 : 0)) { EasingFunction = Spring };
        _tilt.BeginAnimation(RotateTransform.AngleProperty, To(on ? -1.6 : 0));
        _shrink.BeginAnimation(ScaleTransform.ScaleXProperty, To(on ? .97 : 1));
        _shrink.BeginAnimation(ScaleTransform.ScaleYProperty, To(on ? .97 : 1));
    }

    // Slides into place from this far away. delay: after the moment.
    public void Toss(FileMoment moment, double from, double turn, double delay)
    {
        double start = delay - moment.Age;
        if (!PodMotion.Decorative || start <= -TossMs) return;
        KeyTime At(double ms) => TimeSpan.FromMilliseconds(Math.Max(0, start + ms));
        DoubleAnimationUsingKeyFrames Run(double first, double last, double ms, IEasingFunction? ease) => new() { FillBehavior = FillBehavior.Stop, KeyFrames =
            { new DiscreteDoubleKeyFrame(first, TimeSpan.Zero), new DiscreteDoubleKeyFrame(first, At(0)), new EasingDoubleKeyFrame(last, At(ms), ease) } };
        _slide.BeginAnimation(TranslateTransform.YProperty, Run(from, 0, TossMs, new BezierEase(Bounce)));
        if (turn != 0) _turn.BeginAnimation(RotateTransform.AngleProperty, Run(turn, 0, TossMs, new BezierEase(Bounce)));
        BeginAnimation(OpacityProperty, Run(0, 1, TossMs * .4, null));
    }

    // Copies the files wherever they're dropped. Nothing closes meanwhile.
    public void Drag(IDataObject data)
    {
        if (MainWindow.Instance != null) MainWindow.Instance.AodView.IsDragging = true;
        try { DragDrop.DoDragDrop(this, data, DragDropEffects.Copy); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
        finally { if (MainWindow.Instance != null) MainWindow.Instance.AodView.IsDragging = false; }
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) { _pressedAt = e.GetPosition(this); base.OnPreviewMouseLeftButtonDown(e); }
    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e) { _pressedAt = null; base.OnPreviewMouseLeftButtonUp(e); }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (_pressedAt is not { } start || e.LeftButton != MouseButtonState.Pressed) { _pressedAt = null; return; }
        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressedAt = null;
        ReleaseMouseCapture();
        DragRequested?.Invoke();
    }
}

// A button of an open card: black with its words in the card's colour, or only an outline.
public sealed class CardButton : Button
{
    public const double ButtonHeight = 24;
    private static readonly ControlTemplate Full = Look("Background='Black'"), Outlined = Look("Background='Transparent' BorderBrush='Black' BorderThickness='1'");
    private readonly MovingText _words;
    private readonly string _label;

    public string Label => _words.Text;

    public CardButton(string label, Color? fill, Action press, Geometry? icon = null)
    {
        _label = label;
        var ink = fill is { } colour ? PodPill.Frozen(colour) : Brushes.Black;
        _words = new MovingText(10, 13, ink, spare: 8) { VerticalAlignment = VerticalAlignment.Center };
        Template = fill != null ? Full : Outlined;
        Height = ButtonHeight; Cursor = Cursors.Hand; Focusable = false; FocusVisualStyle = null;
        if (icon == null) Content = _words;
        else
        {
            var mark = PodHome.Icon(icon, 12, ink);
            mark.Margin = new Thickness(0, 0, 4, 0);
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, _words } };
        }
        AutomationProperties.SetName(this, label);
        Say(null, move: false);
        Click += (_, _) => press();
    }

    // What just happened, in place of the label. null: the label again.
    public void Say(string? said, bool move) => _words.Set(said ?? _label, 650, move);

    private static ControlTemplate Look(string back) => RoundButton.Shape($"<Border x:Name='Back' {back} CornerRadius='12'/>",
        "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Back' Property='Opacity' Value='.82'/></Trigger>");
}

// Buttons side by side, each as wide as the next. Hidden ones take no room.
public sealed class EvenRow : Panel
{
    private readonly double _gap;
    public EvenRow(double gap, params UIElement[] parts) { _gap = gap; foreach (var part in parts) Children.Add(part); }
    private IEnumerable<UIElement> Shown => Children.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed);
    private double Share(double width) => Math.Max(0, (width + _gap) / Math.Max(1, Shown.Count()) - _gap);

    protected override Size MeasureOverride(Size available)
    {
        double height = 0;
        foreach (UIElement child in Children) { child.Measure(new Size(Share(available.Width), available.Height)); height = Math.Max(height, child.DesiredSize.Height); }
        return new Size(double.IsInfinity(available.Width) ? 0 : available.Width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double width = Share(final.Width), left = 0;
        foreach (var child in Shown) { child.Arrange(new Rect(left, 0, width, final.Height)); left += width + _gap; }
        return final;
    }
}

// The black circle that says what the card is about. Its icon can be as heavy as the letters on the right.
public sealed class FileTile : MotionElement
{
    private const double WeighMs = 180, TickAt = 140, TickMs = 800;
    private readonly Glide _weight = new();
    private int _shape = -1;
    private Geometry? _still;
    private Brush _brush = Brushes.White;
    private Color _colour;
    private FileMoment? _landed;

    public FileTile()
    {
        Width = Height = RoundButton.Size;
        HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(RoundButton.Inset, RoundButton.Inset, 0, 0);
        IsHitTestVisible = false;
    }

    // One of SystemShapes, or -1 while a still icon is shown.
    public int Shown => _still == null ? _shape : -1;
    public double Weight => _weight.To;

    public void Set(int shape, double weight, Color colour, FileMoment? landed, bool move)
    {
        bool same = _still == null && shape == _shape;
        Look(shape, null, colour);
        _weight.Set(Math.Round(weight), Now, same && move && PodMotion.Decorative ? WeighMs : 0, Bezier.EaseInOut);
        _landed = PodMotion.Decorative ? landed : null;
        MoveUntil(Math.Max(_weight.End, _landed == null ? 0 : _landed.At + TickAt + TickMs));
    }

    public void Set(Geometry still, Color colour) { Look(-1, still, colour); InvalidateVisual(); }

    private void Look(int shape, Geometry? still, Color colour)
    {
        (_shape, _still) = (shape, still);
        if (colour != _colour) _brush = PodPill.Frozen(_colour = colour);
    }

    // The tick starts thin, gets heavy and settles.
    internal static double TickWeight(double age, double rest)
    {
        double p = Math.Clamp((age - TickAt) / TickMs, 0, 1);
        return p < .6 ? Mix(100, 700, p / .6) : Mix(700, rest, (p - .6) / .4);
    }

    protected override void OnRender(DrawingContext draw)
    {
        var centre = new Point(RoundButton.Size / 2, RoundButton.Size / 2);
        draw.DrawEllipse(Brushes.Black, null, centre, centre.X, centre.Y);
        if (_still != null) StillIcon(draw, _still, RoundButton.IconSize, centre, _brush);
        else if (_shape >= 0) Icon(draw, _shape, _landed != null ? TickWeight(_landed.Age, _weight.At(Now)) : _weight.At(Now), 1, RoundButton.IconSize, centre, _brush);
    }

    // One of MaterialSymbols, whose drawings are 960 high with 0 at the bottom.
    internal static void StillIcon(DrawingContext draw, Geometry icon, double size, Point centre, Brush brush)
    {
        draw.PushTransform(new MatrixTransform(size / 960, 0, 0, size / 960, centre.X - size / 2, centre.Y + size / 2));
        draw.DrawGeometry(brush, null, icon);
        draw.Pop();
    }
}

// What kind of file it is, in huge letters; or how many there are.
public sealed class FileType : MotionElement
{
    private const double GlideMs = 180, FadeMs = 200, DropAt = 180, DropMs = 480, DropFrom = -46;
    private readonly double _most, _room, _tight, _lineHeight;
    private readonly bool _right;
    private readonly Glide _weight = new();
    private double _changed = double.NegativeInfinity;
    private FileMoment? _landed;

    // most: the largest letters. room: the widest they get. tight: how much closer together, in ems. right: against the right edge, not in the middle.
    public FileType(double most, double room, double tight, double lineHeight, bool right)
    { (_most, _room, _tight, _lineHeight, _right) = (most, room, tight, lineHeight, right); IsHitTestVisible = false; }

    public string Text { get; private set; } = "";
    public double Weight => _weight.To;
    public double LetterSize { get; private set; }
    // At its heaviest, so the words beside it never move.
    public double WidestWidth => Text.Length == 0 ? 0 : Math.Ceiling(LetterSize * Ems(Text, FilesLook.Heavy, _tight));

    private static double Ems(string text, double weight, double tight) => text.Sum(c => ShapeBlend.LetterAdvance(c, weight) - tight);

    public void Set(string text, double weight, FileMoment? landed, bool move)
    {
        move &= PodMotion.Decorative;
        bool same = text == Text;
        if (!same)
        {
            Text = text;
            LetterSize = text.Length == 0 ? 0 : Math.Min(_most, Math.Floor(_room / Ems(text, FilesLook.Heavy, _tight)));
            _changed = move ? Now : double.NegativeInfinity;
            AutomationProperties.SetName(this, text);
        }
        _weight.Set(Math.Round(weight), Now, move && same ? GlideMs : 0, Bezier.EaseInOut);
        _landed = PodMotion.Decorative ? landed : null;
        MoveUntil(Math.Max(_weight.End, Math.Max(_changed + FadeMs, _landed == null ? 0 : _landed.At + DropAt + DropMs)));
    }

    protected override void OnRender(DrawingContext draw)
    {
        if (Text.Length == 0) return;
        double now = Now, weight = _weight.At(now), size = LetterSize, width = size * Ems(Text, weight, _tight), y = 0, seen = 1;
        if (_landed is { } landed && landed.Age < DropAt + DropMs)
        {
            double p = (landed.Age - DropAt) / DropMs;
            (y, seen) = (Mix(DropFrom, 0, DragButton.Bounce.At(p)), Math.Clamp(p / .3, 0, 1));
        }
        else seen = Math.Clamp((now - _changed) / FadeMs, 0, 1);
        double x = _right ? ActualWidth - width : (ActualWidth - width) / 2, baseline = AlloText.Baseline(0, _lineHeight, size) + y;
        if (seen < 1) draw.PushOpacity(seen);
        foreach (char c in Text)
        {
            BigType.Letter(draw, c, weight, size, new Matrix(1, 0, 0, 1, x, baseline), Brushes.Black);
            x += size * (ShapeBlend.LetterAdvance(c, weight) - _tight);
        }
        if (seen < 1) draw.Pop();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedPeer(this, AutomationControlType.Text);
}

// The size and what comes after it, in digits that don't jump about.
public sealed class FileDetail : MotionElement
{
    private const double Size = 10, Gap = 5;
    public string Strong { get; private set; } = "";
    public string Rest { get; private set; } = "";
    public string Text => Rest.Length == 0 ? Strong : Strong.Length == 0 ? Rest : Strong + " " + Rest;

    public FileDetail() { Height = 13; IsHitTestVisible = false; }

    public void Set(string strong, string rest)
    {
        if (strong == Strong && rest == Rest) return;
        (Strong, Rest) = (strong, rest);
        AutomationProperties.SetName(this, Text);
        InvalidateMeasure();
        InvalidateVisual();
    }

    private double RestAt => Strong.Length == 0 ? 0 : AlloText.NumberWidth(Strong, 600, Size) + Gap;
    protected override Size MeasureOverride(Size available) => new(Math.Min(available.Width, RestAt + AlloText.NumberWidth(Rest, 500, Size)), Height);

    protected override void OnRender(DrawingContext draw)
    {
        double baseline = AlloText.Baseline(0, 13, Size);
        draw.PushClip(new RectangleGeometry(new Rect(0, -2, ActualWidth, 17)));
        if (Strong.Length > 0) AlloText.Number(draw, Strong, 600, Size, new Point(0, baseline), Brushes.Black, Dpi);
        if (Rest.Length > 0) AlloText.Number(draw, Rest, 500, Size, new Point(RestAt, baseline), Brushes.Black, Dpi);
        draw.Pop();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedPeer(this, AutomationControlType.Text);
}

// The card's new colour sweeping over the one it had. The card itself has already changed.
public sealed class CardSweep : MotionElement
{
    private readonly double _ms;
    private FileMoment? _moment;
    private Brush _from = Brushes.Transparent, _to = Brushes.Transparent;

    public CardSweep(double ms) { _ms = ms; IsHitTestVisible = false; }
    public bool Sweeping => _moment is { } moment && moment.Age < _ms;

    public void Set(FileMoment? moment, Color to)
    {
        if (moment?.From is not { } from || from == to || !PodMotion.Decorative) moment = null;
        if (moment == _moment) return;
        _moment = moment;
        if (moment != null) (_from, _to) = (PodPill.Frozen(moment.From!.Value), PodPill.Frozen(to));
        MoveUntil(moment == null ? 0 : moment.At + _ms);
    }

    protected override void OnRender(DrawingContext draw)
    {
        if (!Sweeping || ActualWidth <= 0) return;
        double left = 1.02 * ActualWidth * (1 - Bezier.Out.At(_moment!.Age / _ms));
        draw.DrawRectangle(_from, null, new Rect(RenderSize));
        draw.DrawRoundedRectangle(_to, null, new Rect(_moment.FromRight ? left : -left, 0, ActualWidth, ActualHeight), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius);
    }
}

// One file in a list: its type, its name, and its size, speed or age.
public sealed class FileRow : DragButton
{
    private readonly MovingText _type;
    private readonly MovingText _name = new(12, 16) { VerticalAlignment = VerticalAlignment.Center };
    private readonly FileDetail _value = new() { VerticalAlignment = VerticalAlignment.Center };

    public string FileName => _name.Text;
    public string Type => _type.Text;
    public double TypeWeight => _type.Weight;
    public string Value => _value.Text;

    // type: null while it's hidden.
    public FileRow(string? type, Color colour)
    {
        Height = 30; Tilts = true;
        var ink = PodPill.Frozen(colour);
        _type = new MovingText(10, 13, ink) { Centred = true, VerticalAlignment = VerticalAlignment.Center };
        _type.Set(type ?? "", 800);
        var chip = new Border { Background = Brushes.Black, CornerRadius = new CornerRadius(7), MinWidth = 30, Height = 22, Padding = new Thickness(5, 0, 5, 0),
            Child = type == null ? PodHome.Icon(MaterialSymbols.VisibilityOffRounded, 12, ink) : _type };
        var row = new DockPanel { Margin = new Thickness(4, 0, 8, 0) };
        DockPanel.SetDock(chip, Dock.Left);
        DockPanel.SetDock(_value, Dock.Right);
        chip.Margin = new Thickness(0, 0, 6, 0);
        _value.Margin = new Thickness(6, 0, 0, 0);
        foreach (var part in new UIElement[] { chip, _value, _name }) row.Children.Add(part);
        Content = new Border { Height = 30, Background = PodPill.Track, CornerRadius = new CornerRadius(10), Child = row };
    }

    public void Set(string name, string value, double weight, bool move)
    {
        _name.Set(name, 600, move);
        _value.Set("", value);
        _type.Set(_type.Text, weight);
        AutomationProperties.SetName(this, $"{name}, {value}");
    }
}
