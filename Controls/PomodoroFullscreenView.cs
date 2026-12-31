using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AgyPet.Config;
using AgyPet.Modules.Pomodoro;

namespace AgyPet.Controls;

public enum PomodoroFullscreenStage
{
    Focus,
    Break,
    // A break ended and the next focus waits for Start focus.
    AwaitingFocus,
    // The last period finished while the full screen was open.
    Done
}

// What the full-screen timer shows. Built from the module's state by FromState, or by hand for previews.
public sealed record PomodoroFullscreenModel(
    PomodoroFullscreenStage Stage,
    bool Running,
    string Time,
    double FillFraction,
    IReadOnlyList<PomodoroSegment> Segments,
    int CurrentSegment,
    double Weight,
    bool LastSeconds = false)
{
    public static PomodoroFullscreenModel FromState(PomodoroState s, DateTimeOffset now, bool breakAfterLastFocus)
    {
        var segments = PomodoroSegment.Build(s.FocusMinutes, s.BreakMinutes, s.Repeat, breakAfterLastFocus);
        var stage = s.Phase switch
        {
            PomodoroPhase.Break => PomodoroFullscreenStage.Break,
            PomodoroPhase.AwaitingFocus => PomodoroFullscreenStage.AwaitingFocus,
            _ => PomodoroFullscreenStage.Focus
        };
        string time = stage == PomodoroFullscreenStage.AwaitingFocus
            ? PomodoroEngine.Format(s.FocusLength)
            : PomodoroEngine.Format(PomodoroEngine.RemainingAt(s, now));
        bool isBreak = stage == PomodoroFullscreenStage.Break;
        int current = segments.FindIndex(g => g.Cycle == s.Cycle && g.IsBreak == isBreak);
        return new PomodoroFullscreenModel(stage, s.Running, time, PomodoroEngine.FractionRemaining(s, now), segments, current,
            PomodoroLook.Weight(s.Phase, PomodoroLook.Passed(s, now), PomodoroLook.ScreenLow), s.Running && PomodoroEngine.RemainingAt(s, now) <= TimeSpan.FromSeconds(10));
    }

    // The digits stay as heavy as the last period left them.
    public static PomodoroFullscreenModel Done(PomodoroState finished, bool breakAfterLastFocus) =>
        new(PomodoroFullscreenStage.Done, false, "00:00", 0,
            PomodoroSegment.Build(finished.FocusMinutes, finished.BreakMinutes, finished.Repeat, breakAfterLastFocus), -1,
            PomodoroLook.Weight(finished.Phase, 1, PomodoroLook.ScreenLow));

    // Each period's length and how much of it is done, for the lines along the bottom.
    public IEnumerable<(double Length, double Done)> Lines => Segments.Select((s, i) =>
        ((double)s.Minutes, Stage == PomodoroFullscreenStage.Done || i < CurrentSegment ? 1 : i > CurrentSegment || Stage == PomodoroFullscreenStage.AwaitingFocus ? 0 : 1 - FillFraction));
}

// One period of the session, for the line row: focus and break lengths drawn to scale.
public sealed record PomodoroSegment(int Cycle, bool IsBreak, int Minutes)
{
    public static List<PomodoroSegment> Build(int focusMinutes, int breakMinutes, int repeat, bool breakAfterLastFocus)
    {
        var list = new List<PomodoroSegment>();
        for (int cycle = 1; cycle <= Math.Max(1, repeat); cycle++)
        {
            list.Add(new PomodoroSegment(cycle, false, focusMinutes));
            if (cycle < repeat || breakAfterLastFocus) list.Add(new PomodoroSegment(cycle, true, breakMinutes));
        }
        return list;
    }
}

// The full-screen Pomodoro: the period's colour drains to the left through a wide, eased fade into white, huge digits in the
// middle get heavier through a focus and lighter through a break, and the session's periods fill up along the bottom, to scale.
// Laid out in the 1440 × 1024 design frame and scaled uniformly to the screen, with the edges kept anchored.
public sealed class PomodoroFullscreenView : Grid
{
    public const double DesignWidth = 1440, DesignHeight = 1024;
    public const double LinesWidth = 410, LineGap = 8, LineHeight = 10;
    public const double DigitSize = 403, DigitLineHeight = 520, WordSize = 345, Lift = 31; // the time sits a little above the middle
    public const double ButtonHeight = 71, ButtonGap = 16, ButtonsCenterOffset = 323.5; // design top 800, centre 835.5
    public const double ExitSize = 48, ExitInset = 48, LinesBottom = 36;

    private readonly PomodoroBackdrop _backdrop = new(screen: true);
    private readonly Grid _frame = new();
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly PomodoroDigits _digits = new(DigitSize, DigitLineHeight)
        { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 2 * Lift) };
    private readonly Grid _content = new(); // what a changeover's word hides
    private readonly PomodoroWord _word;
    private readonly PomodoroLines _lines = new(LineHeight, LineGap, track: 51)
    {
        Width = LinesWidth,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness(0, 0, 0, LinesBottom)
    };
    private readonly StackPanel _buttons = new()
    {
        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Button _primary, _secondary, _exit;
    private readonly TextBlock _primaryText, _secondaryText;

    private PomodoroFullscreenModel? _model;
    private bool _controlsShown = true;

    public event EventHandler? PrimaryRequested;   // Pause, Resume, Start focus, or Close when done
    public event EventHandler? SecondaryRequested; // End session, or Start again when done
    public event EventHandler? ExitRequested;

    public PomodoroFullscreenView()
    {
        Background = Brushes.White;
        ClipToBounds = true;
        Children.Add(_backdrop);

        _frame.LayoutTransform = _scale;
        _frame.HorizontalAlignment = HorizontalAlignment.Left;
        _frame.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(_frame);

        _word = new PomodoroWord(WordSize, -.03, _content) { Margin = new Thickness(0, 0, 0, 2 * Lift) };
        _content.Children.Add(_digits);
        _frame.Children.Add(_content);
        _frame.Children.Add(_word);

        (_primary, _, _primaryText) = CreatePill(filled: true);
        (_secondary, _, _secondaryText) = CreatePill(filled: false);
        _secondary.Margin = new Thickness(ButtonGap, 0, 0, 0);
        _primary.Click += (_, _) => PrimaryRequested?.Invoke(this, EventArgs.Empty);
        _secondary.Click += (_, _) => SecondaryRequested?.Invoke(this, EventArgs.Empty);
        _buttons.Children.Add(_primary);
        _buttons.Children.Add(_secondary);
        _buttons.RenderTransform = new TranslateTransform(0, ButtonsCenterOffset);
        _content.Children.Add(_buttons);

        _exit = CreateExitButton(Brushes.Black);
        _exit.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
        _frame.Children.Add(_exit);

        _frame.Children.Add(_lines);

        SizeChanged += (_, _) => Relayout();
    }

    public PomodoroFullscreenModel? Model => _model;
    public bool ControlsShown => _controlsShown;
    public string PrimaryLabel => _primaryText.Text;
    public string SecondaryLabel => _secondaryText.Text;
    public Color PrimaryTextColor => ((SolidColorBrush)_primaryText.Foreground).Color;
    public PomodoroDigits Digits => _digits;
    public PomodoroBackdrop Backdrop => _backdrop;
    public PomodoroLines Lines => _lines;
    public string Word => _word.Shown;

    // Controls stay up whenever the timer isn't running; while it runs the window shows them on mouse movement.
    public static bool ControlsPinned(PomodoroFullscreenModel m) => !m.Running;

    // moment: the word of a period that just changed.
    public void Apply(PomodoroFullscreenModel model, PomodoroMoment? moment = null)
    {
        _model = model;
        var colour = model.Stage == PomodoroFullscreenStage.Break ? PomodoroModule.BreakColor : PomodoroModule.FocusColor;

        _digits.Set(model.Time, model.Weight, thump: model.LastSeconds);
        _word.Play(moment);
        _backdrop.Apply(model.FillFraction, colour, moment);
        _lines.Apply(model.Lines);

        (_primaryText.Text, _secondaryText.Text) = model.Stage switch
        {
            PomodoroFullscreenStage.Done => ("Close", "Start again"),
            PomodoroFullscreenStage.AwaitingFocus => ("Start focus", "End session"),
            _ => (model.Running ? "Pause" : "Resume", "End session")
        };
        _primaryText.Foreground = Brushes.White;
    }

    public void SetControlsShown(bool shown, bool animate)
    {
        if (_controlsShown == shown && animate) return;
        _controlsShown = shown;
        foreach (var element in new UIElement[] { _buttons, _exit })
        {
            element.IsHitTestVisible = shown;
            if (animate && PodMotion.Morphs)
                element.BeginAnimation(OpacityProperty, new DoubleAnimation(shown ? 1 : 0, TimeSpan.FromMilliseconds(shown ? 160 : 400)));
            else
            {
                element.BeginAnimation(OpacityProperty, null);
                element.Opacity = shown ? 1 : 0;
            }
        }
    }

    // The frame is the design's 1440 × 1024 scaled to fit, then stretched along the longer side so the
    // corner icon and the bottom lines stay at the screen's edges.
    private void Relayout()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double s = Math.Min(w / DesignWidth, h / DesignHeight);
        _scale.ScaleX = _scale.ScaleY = s;
        _frame.Width = w / s;
        _frame.Height = h / s;
    }

    private static (Button, Border, TextBlock) CreatePill(bool filled)
    {
        var text = new TextBlock
        {
            FontSize = 36, FontWeight = FontWeights.Medium, LineHeight = 47,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Foreground = Brushes.Black, VerticalAlignment = VerticalAlignment.Center
        };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "Allo");
        var body = new Border
        {
            Height = ButtonHeight,
            CornerRadius = new CornerRadius(ButtonHeight / 2),
            BorderBrush = Brushes.Black,
            BorderThickness = new Thickness(4),
            Background = filled ? Brushes.Black : Brushes.Transparent,
            Padding = new Thickness(24, 8, 24, 8),
            Child = text
        };
        var button = new Button
        {
            Content = body, Cursor = Cursors.Hand, Focusable = false,
            Template = PlainTemplate(filled ? 0.82 : 1, filled ? null : Color.FromArgb(0x1F, 0, 0, 0))
        };
        return (button, body, text);
    }

    // A bare template: the content as is, with a hover cue (dim for the filled pill, a faint wash behind the outlined one).
    private static ControlTemplate PlainTemplate(double hoverOpacity, Color? hoverWash)
    {
        var root = new FrameworkElementFactory(typeof(Grid), "Root");
        root.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        var wash = new FrameworkElementFactory(typeof(Border), "Wash");
        wash.SetValue(Border.CornerRadiusProperty, new CornerRadius(ButtonHeight / 2));
        root.AppendChild(wash);
        root.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(Button)) { VisualTree = root };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        if (hoverOpacity < 1) hover.Setters.Add(new Setter(UIElement.OpacityProperty, hoverOpacity, "Root"));
        if (hoverWash is { } c) hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(c), "Wash"));
        template.Triggers.Add(hover);
        return template;
    }

    // The way out, in the top-left corner. Shared with the full-screen clock.
    internal static Button CreateExitButton(Brush brush)
    {
        var button = new Button
        {
            Width = ExitSize, Height = ExitSize,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(ExitInset, ExitInset, 0, 0),
            Cursor = Cursors.Hand, Focusable = false, ToolTip = "Exit full screen (Esc)",
            Content = PodHome.Icon(MaterialSymbols.CollapseContent, ExitSize, brush),
            Template = PlainTemplate(0.6, null)
        };
        System.Windows.Automation.AutomationProperties.SetName(button, "Exit full screen");
        return button;
    }

}
