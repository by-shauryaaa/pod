using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Modules.Pomodoro;

namespace AgyPet.Controls;

public enum PomodoroField
{
    Focus,
    Break,
    Repeat
}

// Everything the Pomodoro card displays. Headline and Detail say which round it is and when it ends.
public sealed record PomodoroViewModel(
    bool Expanded,
    PomodoroPhase Phase,
    string Time,
    double FillFraction,
    Color FillColor,
    bool Running,
    int Repeat,
    int CurrentCycle,
    int FocusMinutes,
    int BreakMinutes,
    int RepeatSetting,
    bool Locked,
    bool ShowStop,
    string Status,
    string Headline = "",
    string Detail = "",
    bool LastSeconds = false,
    PomodoroMoment? Moment = null)
{
    public double Passed => Phase is PomodoroPhase.Focus or PomodoroPhase.Break ? 1 - FillFraction : 0;
    public double Weight => PomodoroLook.Weight(Phase, Passed, PomodoroLook.CardLow);
}

// Pomodoro content at width S (docs/pomodoro-redesign-plan.md): play or pause, digits that get heavier through a focus and lighter through a
// break, a line per round, and the period's colour draining behind them.
public sealed class PomodoroCardView : Grid
{
    public const double TimeColumnWidth = 52, TimeSize = 17.9;
    private const double TimeLeft = 32, WordSize = 25, SmallText = 10, BigText = 12, ActionHeight = 24;

    private static ControlTemplate Pill(string back) => RoundButton.Shape(back, "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Back' Property='Opacity' Value='.82'/></Trigger>");

    private readonly PomodoroBackdrop _backdrop = new(screen: false);
    private readonly Grid _body = new();
    private readonly PomodoroWord _word;
    private readonly MovingText _headline = new(BigText, 16) { Centred = true };
    private readonly MovingText _detail = new(SmallText, 13) { Centred = true };
    private readonly StackPanel _more = new() { Margin = new Thickness(0, 7, 0, 0), Visibility = Visibility.Collapsed };
    private readonly StackPanel _settings = new(), _session = new();
    private bool? _pauses;
    private Color _iconColour;

    public RoundButton PlayButton { get; } = new() { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(RoundButton.Inset - 8, 0, 0, 0), Cursor = Cursors.Hand };
    public PomodoroDigits Digits { get; } = new(TimeSize, 20) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(TimeLeft, 2, 0, 0) };
    public PomodoroLines Lines { get; } = new(3, 2, track: 71) { Width = TimeColumnWidth, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(TimeLeft, 25, 0, 0) };
    public PomodoroPill FocusPill { get; } = new("Focus", PomodoroSettings.MinFocus, PomodoroSettings.MaxFocus, PomodoroModule.FocusColor);
    public PomodoroPill BreakPill { get; } = new("Break", PomodoroSettings.MinBreak, PomodoroSettings.MaxBreak, PomodoroModule.FocusColor);
    public PomodoroPill RoundsPill { get; } = new("Rounds", PomodoroSettings.MinRepeat, PomodoroSettings.MaxRepeat, PomodoroModule.FocusColor);
    public Button Stop { get; }
    public Button Fullscreen { get; }
    public PomodoroBackdrop Backdrop => _backdrop;
    public MovingIcon PlayIcon => (MovingIcon)PlayButton.Content;
    public string Word => _word.Shown;
    public string Headline => _headline.Text;
    public string Detail => _detail.Text;
    public bool ShowsSettings => _more.IsVisible && _settings.IsVisible;

    public event EventHandler? PlayPauseRequested;
    public event EventHandler? StopRequested;
    public event EventHandler? FullscreenRequested;
    public event EventHandler<(PomodoroField Field, int Direction)>? StepRequested;
    public event EventHandler<(PomodoroField Field, int Value)>? SetRequested;

    public PomodoroCardView()
    {
        Background = Brushes.Transparent;
        _body.Margin = PodVisualSpec.CollapsedPadding;
        _word = new PomodoroWord(WordSize, -.02, _body) { Margin = new Thickness(0, 0, 0, 2) };

        PlayButton.Click += (_, _) => PlayPauseRequested?.Invoke(this, EventArgs.Empty);
        var head = new Grid { Height = 30, Children = { PlayButton, Digits, Lines } };

        foreach (var (pill, field) in new[] { (FocusPill, PomodoroField.Focus), (BreakPill, PomodoroField.Break), (RoundsPill, PomodoroField.Repeat) })
        {
            pill.Stepped += direction => StepRequested?.Invoke(this, (field, direction));
            pill.Dragged += value => SetRequested?.Invoke(this, (field, value));
            pill.Margin = new Thickness(0, field == PomodoroField.Focus ? 0 : 6, 0, 0);
            _settings.Children.Add(pill);
        }

        var stopText = PodHome.Text("Stop", SmallText, FontWeights.SemiBold, "Allo");
        stopText.Foreground = Brushes.White;
        Stop = Action("Stop Pomodoro", stopText, "<Border x:Name='Back' Background='Black' CornerRadius='12'/>");
        Stop.Click += (_, _) => StopRequested?.Invoke(this, EventArgs.Empty);
        Fullscreen = Action("Full screen", PodHome.Icon(MaterialSymbols.ExpandContent, 14, Brushes.Black), "<Border x:Name='Back' Background='Transparent' BorderBrush='Black' BorderThickness='1' CornerRadius='12'/>");
        Fullscreen.ToolTip = "Full screen";
        Fullscreen.Width = ActionHeight;
        Fullscreen.Margin = new Thickness(4, 0, 0, 0);
        Fullscreen.Click += (_, _) => FullscreenRequested?.Invoke(this, EventArgs.Empty);
        var actions = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(Fullscreen, Dock.Right);
        actions.Children.Add(Fullscreen);
        actions.Children.Add(Stop);
        foreach (UIElement part in new UIElement[] { _headline, _detail, actions }) _session.Children.Add(part);

        _more.Children.Add(_settings);
        _more.Children.Add(_session);
        _body.Children.Add(new StackPanel { Children = { head, _more } });
        foreach (UIElement layer in new UIElement[] { _backdrop, _body, _word }) Children.Add(layer);
    }

    private static Button Action(string name, object content, string back)
    {
        var button = new Button { Template = Pill(back), Height = ActionHeight, Cursor = Cursors.Hand, Content = content, FocusVisualStyle = null };
        AutomationProperties.SetName(button, name);
        return button;
    }

    public void Apply(PomodoroViewModel vm)
    {
        bool seen = IsVisible && Opacity > 0;
        _body.Margin = vm.Expanded ? PodVisualSpec.ExpandedPadding : PodVisualSpec.CollapsedPadding;

        double weight = vm.Weight;
        Digits.Set(vm.Time, weight, thump: vm.LastSeconds && seen);
        Lines.Apply(Enumerable.Range(1, Math.Max(1, vm.Repeat)).Select(round => (1.0, PomodoroLook.RoundDone(vm.Phase, vm.CurrentCycle, round, vm.Passed))));
        ShowIcon(vm, weight);
        _backdrop.Apply(vm.FillFraction, vm.FillColor, vm.Moment);
        if (_word.Play(vm.Moment) && seen) PodCardHost.Squash(this);

        // Words first: a line only moves when it changes in front of you.
        bool moves = seen && _more.IsVisible;
        _headline.Set(vm.Headline, 650, moves);
        _detail.Set(vm.Detail, 500, moves);
        FocusPill.Apply(vm.FocusMinutes, moves);
        BreakPill.Apply(vm.BreakMinutes, moves);
        RoundsPill.Apply(vm.RepeatSetting, moves);
        _settings.Visibility = vm.Locked ? Visibility.Collapsed : Visibility.Visible;
        _session.Visibility = vm.ShowStop ? Visibility.Visible : Visibility.Collapsed;
        _more.Visibility = vm.Expanded ? Visibility.Visible : Visibility.Collapsed;

        AutomationProperties.SetHelpText(this, vm.Status);
        ToolTip = vm.Status;
    }

    // As heavy as the digits. Before starting and while waiting it stays easy to see.
    private void ShowIcon(PomodoroViewModel vm, double weight)
    {
        bool changes = _pauses != vm.Running || _iconColour != vm.FillColor;
        if (changes)
        {
            (_pauses, _iconColour) = (vm.Running, vm.FillColor);
            PlayButton.Content = new MovingIcon(vm.Running ? SystemShapes.Pause : SystemShapes.Play, RoundButton.IconSize, PodPill.Frozen(vm.FillColor));
        }
        PlayIcon.Weigh(vm.Phase is PomodoroPhase.Idle or PomodoroPhase.AwaitingFocus ? 500
            : 200 + 500 * (weight - PomodoroLook.CardLow) / (PomodoroLook.Heavy - PomodoroLook.CardLow), glide: !changes);
        AutomationProperties.SetName(PlayButton, vm.Running ? "Pause" : vm.Locked && vm.Phase != PomodoroPhase.AwaitingFocus ? "Resume" : "Start focus");
    }
}
