using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace AgyPet.Controls;

public enum PomodoroField
{
    Focus,
    Break,
    Repeat
}

// Everything the Pomodoro card displays.
public sealed record PomodoroViewModel(
    bool Expanded,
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
    string Status);

// Pomodoro content at width S: play/pause, the remaining time in fixed-width digit cells
// (so it never shifts as it counts), one line per cycle (current thicker) and a draining fill.
public partial class PomodoroCardView : UserControl
{
    public const double TimeColumnWidth = 52.0;   // S card 100 − 40 text start − 8 padding
    public const double ThinLine = 2.0;
    public const double CurrentLine = 3.5;
    public const double LineGap = 2.0;

    private static double? _fittedFontSize;
    private static double _digitWidth;
    private static double _colonWidth;

    private string _time = "";
    private int _lineCount = -1;
    private int _currentLine = -1;
    private double _fillFraction;

    public event EventHandler? PlayPauseRequested;
    public event EventHandler? StopRequested;
    public event EventHandler<(PomodoroField Field, int Direction)>? StepRequested;

    public PomodoroCardView()
    {
        InitializeComponent();
    }

    public double TimeFontSize => FitTime().size;

    public void Apply(PomodoroViewModel vm)
    {
        ContentPanel.Margin = vm.Expanded ? PodVisualSpec.ExpandedPadding : PodVisualSpec.CollapsedPadding;
        ExpandedPanel.Visibility = vm.Expanded ? Visibility.Visible : Visibility.Collapsed;

        PlayGlyph.Data = vm.Running ? MaterialSymbols.Pause : MaterialSymbols.PlayArrow;
        // The play triangle's visual centre sits right of its box; nudge it to look centred.
        PlayGlyph.Margin = vm.Running ? new Thickness(0) : new Thickness(1.5, 0, 0, 0);
        AutomationProperties.SetName(PlayButton, vm.Running ? "Pause" : vm.Locked ? "Resume" : "Start focus");
        AutomationProperties.SetHelpText(this, vm.Status);
        ToolTip = vm.Status;

        SetTime(vm.Time);
        SetLines(vm.Repeat, vm.CurrentCycle);

        _fillFraction = Math.Clamp(vm.FillFraction, 0, 1);
        Fill.Background = new SolidColorBrush(vm.FillColor);
        UpdateFill();

        FocusValue.Text = $"{vm.FocusMinutes:00}:00";
        BreakValue.Text = $"{vm.BreakMinutes:00}:00";
        RepeatValue.Text = vm.RepeatSetting.ToString(CultureInfo.InvariantCulture);
        foreach (var b in new ButtonBase[] { FocusMinus, FocusPlus, BreakMinus, BreakPlus, RepeatMinus, RepeatPlus })
            b.IsEnabled = !vm.Locked;
        StopButton.Visibility = vm.ShowStop ? Visibility.Visible : Visibility.Collapsed;
    }

    // Largest Geist SemiBold size at which "88:88" fits the 52-DIP column (14–20 DIP).
    private (double size, double digit, double colon) FitTime()
    {
        if (_fittedFontSize is { } cached) return (cached, _digitWidth, _colonWidth);
        var typeface = new Typeface(TimeFontFamily(), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double Width(string s, double size) =>
            new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, Brushes.Black, dpi).WidthIncludingTrailingWhitespace;

        double digitAt1 = 0;
        for (char c = '0'; c <= '9'; c++) digitAt1 = Math.Max(digitAt1, Width(c.ToString(), 100) / 100);
        double colonAt1 = Width(":", 100) / 100;
        // Cells snap to whole device pixels (layout rounding), so fit the rounded widths.
        double DevicePixels(double dips) => Math.Ceiling(dips * dpi - 1e-6) / dpi;
        double size = 20;
        while (size > 14 && 4 * DevicePixels(digitAt1 * size) + DevicePixels(colonAt1 * size) > TimeColumnWidth) size -= 0.5;
        _fittedFontSize = size;
        _digitWidth = DevicePixels(digitAt1 * size);
        _colonWidth = DevicePixels(colonAt1 * size);
        return (size, _digitWidth, _colonWidth);
    }

    private FontFamily TimeFontFamily() =>
        TryFindResource("Geist") as FontFamily ?? new FontFamily("Segoe UI");

    private void SetTime(string time)
    {
        if (time == _time) return;
        var (size, digit, colon) = FitTime();
        if (TimeCells.Children.Count != time.Length)
        {
            TimeCells.Children.Clear();
            foreach (char _ in time)
            {
                TimeCells.Children.Add(new TextBlock
                {
                    FontFamily = TimeFontFamily(),
                    FontWeight = FontWeights.SemiBold,
                    FontSize = size,
                    Foreground = Brushes.Black,
                    TextAlignment = TextAlignment.Center,
                    LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                    LineHeight = Math.Ceiling(size * 1.1)
                });
            }
        }
        for (int i = 0; i < time.Length; i++)
        {
            var cell = (TextBlock)TimeCells.Children[i];
            cell.Text = time[i].ToString();
            cell.Width = time[i] == ':' ? colon : digit;
        }
        _time = time;
        AutomationProperties.SetName(TimeCells, time);
    }

    private void SetLines(int count, int current)
    {
        count = Math.Max(1, count);
        if (count != _lineCount)
        {
            CycleLines.Children.Clear();
            CycleLines.ColumnDefinitions.Clear();
            for (int i = 0; i < count; i++)
            {
                if (i > 0) CycleLines.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LineGap) });
                CycleLines.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var line = new Border { Background = Brushes.Black, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(line, i * 2);
                CycleLines.Children.Add(line);
            }
            _lineCount = count;
            _currentLine = -1;
        }
        if (current == _currentLine) return;
        for (int i = 0; i < CycleLines.Children.Count; i++)
        {
            var line = (Border)CycleLines.Children[i];
            double h = i == current - 1 ? CurrentLine : ThinLine;
            line.Height = h;
            line.CornerRadius = new CornerRadius(h / 2);
        }
        _currentLine = current;
    }

    private void UpdateFill()
    {
        double width = Root.ActualWidth;
        double height = Root.ActualHeight;
        Fill.Width = Math.Max(0, width * _fillFraction);
        Fill.Visibility = _fillFraction > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Follow the card's rounded shape: left corners round with the card, right edge square.
        Fill.Clip = width > 0 && height > 0
            ? new RectangleGeometry(new Rect(0, 0, width, height), PodVisualSpec.CardCornerRadius, PodVisualSpec.CardCornerRadius)
            : null;
    }

    private void Root_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateFill();

    private void PlayButton_Click(object sender, RoutedEventArgs e) => PlayPauseRequested?.Invoke(this, EventArgs.Empty);

    private void StopButton_Click(object sender, RoutedEventArgs e) => StopRequested?.Invoke(this, EventArgs.Empty);

    private void Step_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag }) return;
        var parts = tag.Split(':');
        if (parts.Length == 2 && Enum.TryParse<PomodoroField>(parts[0], out var field) && int.TryParse(parts[1], out int direction))
            StepRequested?.Invoke(this, (field, direction));
    }
}
