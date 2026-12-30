using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AgyPet.Controls;

// One choice in a pill row. Without an icon it's a name (apps); with one, only the chosen one shows its name (outputs).
public sealed record PillChoice(string Key, string Name, OutputKind? Icon = null);

// A pill with a few choices side by side and a highlight that slides to the one that's picked (docs/music-redesign-plan.md).
public sealed class PillRow : Canvas
{
    private static readonly BezierEase Slide = new(new Bezier(.3, 1.3, .5, 1));
    private readonly Border _highlight = new() { Height = PodPill.Height, CornerRadius = new CornerRadius(PodPill.Radius) };
    private readonly List<(RadioButton Button, PillFace Face)> _buttons = new();
    private Color _surface;
    private string _built = "";

    public IReadOnlyList<PillChoice> Choices { get; private set; } = [];
    public int Selected { get; private set; } = -1;
    public IReadOnlyList<RadioButton> Buttons => _buttons.ConvertAll(b => b.Button);
    public event Action<string>? Picked;

    public PillRow(string name)
    {
        Width = PodPill.Width; Height = PodPill.Height;
        Clip = new RectangleGeometry(new Rect(0, 0, PodPill.Width, PodPill.Height), PodPill.Radius, PodPill.Radius);
        AutomationProperties.SetName(this, name);
        Children.Add(new Border { Width = PodPill.Width, Height = PodPill.Height, CornerRadius = new CornerRadius(PodPill.Radius), Background = PodPill.Track });
        Children.Add(_highlight);
    }

    // How wide each choice is. Icons shrink so that the name in use always has room to be read.
    public static double[] Widths(int count, int selected, bool icons)
    {
        var widths = new double[count];
        double small = !icons ? PodPill.Width / count : count <= 4 ? 28 : count == 5 ? 26 : Math.Clamp((PodPill.Width - 64) / (count - 1), 16, 24);
        for (int i = 0; i < count; i++) widths[i] = icons && i == selected ? PodPill.Width - small * (count - 1) : small;
        return widths;
    }

    public void Apply(IReadOnlyList<PillChoice> choices, int selected, Color surface, bool move)
    {
        Visibility = choices.Count < 2 ? Visibility.Collapsed : Visibility.Visible;
        if (choices.Count < 2) return;
        selected = Math.Clamp(selected, 0, choices.Count - 1);
        if (surface != _surface || _highlight.Background == null) _highlight.Background = PodPill.Soft(_surface = surface);
        string built = string.Join('\u001f', choices.Select(c => $"{c.Key}\u001e{c.Name}\u001e{c.Icon}"));
        bool same = built == _built;
        if (!same) { Build(choices); _built = built; }
        if (same && selected == Selected && _buttons[selected].Button.IsChecked == true) return;
        Selected = selected;
        move &= same && PodMotion.Morphs;

        var widths = Widths(choices.Count, selected, choices[0].Icon != null);
        double left = 0;
        for (int i = 0; i < choices.Count; i++)
        {
            var (button, face) = _buttons[i];
            Glide(button, left, widths[i], move);
            if (i == selected) Glide(_highlight, left, widths[i], move);
            button.IsChecked = i == selected;
            face.Choose(i == selected, move);
            left += widths[i];
        }
    }

    private static void Glide(FrameworkElement part, double left, double width, bool move)
    {
        if (!move)
        {
            part.BeginAnimation(LeftProperty, null); part.BeginAnimation(WidthProperty, null);
            SetLeft(part, left); part.Width = width;
            return;
        }
        var duration = TimeSpan.FromMilliseconds(PodPill.SlideMs);
        part.BeginAnimation(LeftProperty, new DoubleAnimation(left, duration) { EasingFunction = Slide });
        part.BeginAnimation(WidthProperty, new DoubleAnimation(width, duration) { EasingFunction = Slide });
    }

    private void Build(IReadOnlyList<PillChoice> choices)
    {
        Choices = choices;
        foreach (var (button, _) in _buttons) Children.Remove(button);
        _buttons.Clear();
        foreach (var choice in choices)
        {
            var face = new PillFace(choice);
            var button = new RadioButton { Content = face, Height = PodPill.Height, Cursor = Cursors.Hand, ToolTip = choice.Name, Template = Plain(choice.Icon != null) };
            AutomationProperties.SetName(button, choice.Name);
            button.Click += (_, e) =>
            {
                e.Handled = true;
                int index = _buttons.FindIndex(b => b.Button == button);
                if (index == Selected) return;
                // What's really in use decides, so the highlight waits for Apply.
                _buttons[Selected].Button.IsChecked = true;
                Picked?.Invoke(choice.Key);
            };
            _buttons.Add((button, face));
            Children.Add(button);
        }
    }

    private static ControlTemplate Plain(bool outlined)
    {
        var border = new FrameworkElementFactory(typeof(Border), "Outline");
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(PodPill.Radius));
        border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        var face = new FrameworkElementFactory(typeof(ContentPresenter));
        face.SetValue(MarginProperty, new Thickness(-1));
        border.AppendChild(face);
        var template = new ControlTemplate(typeof(RadioButton)) { VisualTree = border };
        if (!outlined) return template;
        var hover = new MultiTrigger { Conditions = { new System.Windows.Condition(IsMouseOverProperty, true), new System.Windows.Condition(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false) } };
        hover.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.Black, "Outline"));
        template.Triggers.Add(hover);
        return template;
    }
}

// What one choice looks like: an icon and a name, or only a name that gets heavier when it's picked.
internal sealed class PillFace : MotionElement
{
    private const double IconSize = 13, Side = 6, Gap = 4;
    private readonly PillChoice _choice;
    private readonly Glide _weight = new();
    private bool _chosen;

    public PillFace(PillChoice choice) { _choice = choice; IsHitTestVisible = false; _weight.Set(choice.Icon != null ? 700 : 500, Now, 0, Bezier.Linear); }

    public void Choose(bool chosen, bool move)
    {
        _chosen = chosen;
        if (_choice.Icon == null) _weight.Set(chosen ? 750 : 500, Now, move ? 280 : 0, Bezier.EaseOut);
        MoveUntil(_weight.End);
    }

    protected override void OnRender(DrawingContext draw)
    {
        double width = ActualWidth, middle = PodPill.Height / 2;
        if (width <= 0) return;
        if (_choice.Icon is { } icon && !_chosen) { OutputIcons.Draw(draw, icon, false, 500, IconSize, new Point(width / 2, middle), Brushes.Black); return; }
        double lead = _choice.Icon != null ? IconSize + Gap : 0, room = Math.Max(1, width - 2 * (Side - (lead > 0 ? 0 : 1)) - lead);
        var words = AlloText.Line(_choice.Name, _weight.At(Now), PodPill.TextSize, Brushes.Black, Dpi, room);
        double left = (width - lead - words.WidthIncludingTrailingWhitespace) / 2;
        draw.PushClip(new RectangleGeometry(new Rect(0, 0, width, PodPill.Height)));
        if (_choice.Icon is { } shown) OutputIcons.Draw(draw, shown, false, 500, IconSize, new Point(left + IconSize / 2, middle), Brushes.Black);
        draw.DrawText(words, new Point(left + lead, AlloText.Baseline((PodPill.Height - PodPill.LineHeight) / 2, PodPill.LineHeight, PodPill.TextSize) - words.Baseline));
        draw.Pop();
    }
}
