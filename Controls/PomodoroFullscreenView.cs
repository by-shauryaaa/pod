using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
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
    int CurrentSegment)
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
        return new PomodoroFullscreenModel(stage, s.Running, time, PomodoroEngine.FractionRemaining(s, now), segments, current);
    }

    public static PomodoroFullscreenModel Done(PomodoroState finished, bool breakAfterLastFocus) =>
        new(PomodoroFullscreenStage.Done, false, "00:00", 0,
            PomodoroSegment.Build(finished.FocusMinutes, finished.BreakMinutes, finished.Repeat, breakAfterLastFocus), -1);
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

// The full-screen Pomodoro: the period's colour drains to the right through a wide, eased fade into white,
// huge thin digits sit in the middle, and the session's periods run along the bottom to scale.
// Laid out in the 1440 × 1024 design frame and scaled uniformly to the screen, with the edges kept anchored.
public sealed class PomodoroFullscreenView : Grid
{
    public const double DesignWidth = 1440, DesignHeight = 1024;
    // The fade spans this share of the screen's width. Wide on purpose: the digits carry the precision,
    // the colour only has to be smooth.
    public const double FadeShare = 0.7;
    private const int FadeStops = 32;
    public const double LinesWidth = 410, LineGap = 8, LineHeight = 6, CurrentLineHeight = 10, BreakLineOpacity = 0.4;
    public const double DigitCellWidth = 220, DigitGap = 111, DigitSize = 400, DigitLineHeight = 520;
    public const double ButtonHeight = 71, ButtonGap = 16, ButtonsCenterOffset = 323.5; // design top 800, centre 835.5
    public const double ExitSize = 48, ExitInset = 48, LinesBottom = 36;

    private readonly Rectangle _fill = new() { IsHitTestVisible = false };
    private readonly Grid _frame = new();
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly TextBlock[] _digits = new TextBlock[4];
    private readonly Grid _lines = new()
    {
        Width = LinesWidth, Height = CurrentLineHeight,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness(0, 0, 0, LinesBottom)
    };
    private readonly StackPanel _buttons = new()
    {
        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly Button _primary, _secondary, _exit;
    private readonly TextBlock _primaryText, _secondaryText;
    private readonly Border _primaryBody;

    private PomodoroFullscreenModel? _model;
    private Color _color = PomodoroModule.FocusColor;
    private double _brushSolidEnd = double.NaN;
    private string _segmentsKey = "";
    private bool _controlsShown = true;

    public event EventHandler? PrimaryRequested;   // Pause, Resume, Start focus, or Close when done
    public event EventHandler? SecondaryRequested; // End session, or Start again when done
    public event EventHandler? ExitRequested;

    public PomodoroFullscreenView()
    {
        Background = Brushes.White;
        ClipToBounds = true;
        Children.Add(_fill);

        _frame.LayoutTransform = _scale;
        _frame.HorizontalAlignment = HorizontalAlignment.Left;
        _frame.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(_frame);

        // Digits: mm and ss as two groups of fixed cells, so the time never shifts as it counts.
        var digits = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 4; i++)
        {
            _digits[i] = CreateDigitCell(i, Brushes.Black);
            digits.Children.Add(_digits[i]);
        }
        System.Windows.Automation.AutomationProperties.SetName(digits, "Time left");
        _frame.Children.Add(digits);

        (_primary, _primaryBody, _primaryText) = CreatePill(filled: true);
        (_secondary, _, _secondaryText) = CreatePill(filled: false);
        _secondary.Margin = new Thickness(ButtonGap, 0, 0, 0);
        _primary.Click += (_, _) => PrimaryRequested?.Invoke(this, EventArgs.Empty);
        _secondary.Click += (_, _) => SecondaryRequested?.Invoke(this, EventArgs.Empty);
        _buttons.Children.Add(_primary);
        _buttons.Children.Add(_secondary);
        _buttons.RenderTransform = new TranslateTransform(0, ButtonsCenterOffset);
        _frame.Children.Add(_buttons);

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
    public string ShownTime => _digits[0].Text + _digits[1].Text + ":" + _digits[2].Text + _digits[3].Text;
    public Brush FillBrush => _fill.Fill;
    public IEnumerable<Border> Lines { get { foreach (var c in _lines.Children) if (c is Border b) yield return b; } }

    // Controls stay up whenever the timer isn't running; while it runs the window shows them on mouse movement.
    public static bool ControlsPinned(PomodoroFullscreenModel m) => !m.Running;

    public void Apply(PomodoroFullscreenModel model)
    {
        _model = model;
        _color = model.Stage == PomodoroFullscreenStage.Break ? PomodoroModule.BreakColor : PomodoroModule.FocusColor;

        string t = model.Time.Length == 5 ? model.Time : "00:00";
        _digits[0].Text = t[0].ToString(); _digits[1].Text = t[1].ToString();
        _digits[2].Text = t[3].ToString(); _digits[3].Text = t[4].ToString();

        (_primaryText.Text, _secondaryText.Text) = model.Stage switch
        {
            PomodoroFullscreenStage.Done => ("Close", "Start again"),
            PomodoroFullscreenStage.AwaitingFocus => ("Start focus", "End session"),
            _ => (model.Running ? "Pause" : "Resume", "End session")
        };
        _primaryText.Foreground = Brushes.White;

        ApplyLines(model);
        UpdateFill();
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

    // Solid colour ends here, in screen widths; the fade runs over FadeShare after it. It travels over
    // (1 + fade) so 1 is fully coloured and 0 is fully white, with no jump at either end.
    public static double SolidEnd(double fraction) => fraction * (1 + FadeShare) - FadeShare;

    private void UpdateFill()
    {
        double fraction = _model?.FillFraction ?? 0;
        if (fraction <= 0) { _fill.Fill = null; _brushSolidEnd = double.NaN; return; }
        double solidEnd = SolidEnd(fraction);
        // Only rebuild once the edge has moved half a device pixel or the colour changed.
        double width = Math.Max(1, ActualWidth);
        if (_fill.Fill is LinearGradientBrush { GradientStops.Count: > 0 } current && current.GradientStops[0].Color == _color
            && Math.Abs(solidEnd - _brushSolidEnd) * width < 0.5) return;
        _brushSolidEnd = solidEnd;
        _fill.Fill = FadeBrush(_color, solidEnd);
    }

    // The colour at full strength, then easing to the same colour at zero alpha over white. Smootherstep has
    // flat ends, so there's no visible line where the fade starts or stops.
    public static LinearGradientBrush FadeBrush(Color color, double solidEnd)
    {
        var stops = new GradientStopCollection(FadeStops + 1);
        for (int i = 0; i <= FadeStops; i++)
        {
            double t = (double)i / FadeStops;
            double eased = t * t * t * (t * (t * 6 - 15) + 10);
            stops.Add(new GradientStop(Color.FromArgb((byte)Math.Round(255 * (1 - eased)), color.R, color.G, color.B), t));
        }
        var brush = new LinearGradientBrush(stops, new Point(solidEnd, 0), new Point(solidEnd + FadeShare, 0));
        brush.Freeze();
        return brush;
    }

    private void ApplyLines(PomodoroFullscreenModel model)
    {
        string key = string.Join(",", model.Segments) + "|" + model.CurrentSegment;
        if (key == _segmentsKey) return;
        _segmentsKey = key;
        _lines.Children.Clear();
        _lines.ColumnDefinitions.Clear();
        for (int i = 0; i < model.Segments.Count; i++)
        {
            var segment = model.Segments[i];
            if (i > 0) _lines.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LineGap) });
            _lines.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1, segment.Minutes), GridUnitType.Star) });
            double height = i == model.CurrentSegment ? CurrentLineHeight : LineHeight;
            var line = new Border
            {
                Background = Brushes.Black,
                Height = height,
                CornerRadius = new CornerRadius(height / 2),
                VerticalAlignment = VerticalAlignment.Bottom,
                Opacity = segment.IsBreak ? BreakLineOpacity : 1
            };
            Grid.SetColumn(line, _lines.ColumnDefinitions.Count - 1);
            _lines.Children.Add(line);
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
        _brushSolidEnd = double.NaN;
        UpdateFill();
    }

    private static (Button, Border, TextBlock) CreatePill(bool filled)
    {
        var text = new TextBlock
        {
            FontSize = 36, FontWeight = FontWeights.Medium, LineHeight = 47,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Foreground = Brushes.Black, VerticalAlignment = VerticalAlignment.Center
        };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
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

    // One of the four fixed-width time digits (Geist Mono ExtraLight 400); index 2 starts the second group.
    // Shared with the full-screen clock.
    internal static TextBlock CreateDigitCell(int index, Brush foreground)
    {
        var cell = new TextBlock
        {
            Width = DigitCellWidth,
            FontSize = DigitSize,
            FontWeight = FontWeights.ExtraLight,
            Foreground = foreground,
            TextAlignment = TextAlignment.Center,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            LineHeight = DigitLineHeight,
            Height = DigitLineHeight,
            Margin = new Thickness(index == 2 ? DigitGap : 0, 0, 0, 0)
        };
        cell.SetResourceReference(TextBlock.FontFamilyProperty, "GeistMono");
        return cell;
    }

    // The close_fullscreen icon in the top-left corner. Shared with the full-screen clock.
    internal static Button CreateExitButton(Brush stroke)
    {
        var button = new Button
        {
            Width = ExitSize, Height = ExitSize,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(ExitInset, ExitInset, 0, 0),
            Cursor = Cursors.Hand, Focusable = false, ToolTip = "Exit full screen (Esc)",
            Content = Glyph(PodGlyphs.CloseFullscreen, stroke),
            Template = PlainTemplate(0.6, null)
        };
        System.Windows.Automation.AutomationProperties.SetName(button, "Exit full screen");
        return button;
    }

    // A 24-unit stroked glyph scaled to its box, keeping Material's padding.
    public static FrameworkElement Glyph(Geometry data, Brush stroke) => new Viewbox
    {
        Stretch = Stretch.Uniform,
        Child = new Canvas
        {
            Width = 24, Height = 24,
            Children =
            {
                new Path
                {
                    Data = data, Stroke = stroke, StrokeThickness = 2,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
                }
            }
        }
    };
}

// Stroked 24 × 24 glyphs drawn to match Material Symbols' close_fullscreen and open_in_full.
public static class PodGlyphs
{
    public static Geometry CloseFullscreen { get; } = Frozen("M21,3 L14,10 M14,5 L14,10 L19,10 M3,21 L10,14 M5,14 L10,14 L10,19");
    public static Geometry OpenInFull { get; } = Frozen("M14,10 L21,3 M15,3 L21,3 L21,9 M10,14 L3,21 M3,15 L3,21 L9,21");

    private static Geometry Frozen(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }
}
