using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AgyPet.Controls;

// What the full-screen clock shows: hours and minutes, and the date line under them.
public sealed record ClockFullscreenModel(string Hours, string Minutes, string Date)
{
    // 24-hour: "09 41". 12-hour: "9 41", with am/pm after the date so the digits stay a clean pair.
    public static ClockFullscreenModel From(DateTime now, bool use24Hour, CultureInfo culture)
    {
        string date = now.ToString("dddd, MMMM d", culture);
        if (use24Hour) return new(now.ToString("HH", culture), now.ToString("mm", culture), date);
        string ampm = now.ToString("tt", culture).ToLower(culture);
        return new(now.ToString("%h", culture), now.ToString("mm", culture), string.IsNullOrEmpty(ampm) ? date : $"{date} · {ampm}");
    }
}

// The full-screen clock: white thin digits on black, the date small beneath, and the close icon on hover.
// Uses the Pomodoro full screen's frame and corner icon.
public sealed class ClockFullscreenView : Grid
{
    private const double DigitCellWidth = 220, DigitGap = 111, DigitSize = 400, DigitLineHeight = 520;
    public const double DateSize = 36, DateCenterOffset = 210; // the date sits just under the digits' baseline

    private readonly Grid _frame = new();
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly TextBlock[] _digits = new TextBlock[4];
    private readonly TextBlock _date = new()
    {
        FontSize = DateSize, FontWeight = FontWeights.Medium, Foreground = Brushes.White,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        TextAlignment = TextAlignment.Center
    };
    private readonly Button _exit;
    private bool _controlsShown = true;

    public event EventHandler? ExitRequested;

    public ClockFullscreenView()
    {
        Background = Brushes.Black;
        ClipToBounds = true;

        _frame.LayoutTransform = _scale;
        _frame.HorizontalAlignment = HorizontalAlignment.Left;
        _frame.VerticalAlignment = VerticalAlignment.Top;
        Children.Add(_frame);

        var digits = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 4; i++)
        {
            _digits[i] = DigitCell(i);
            digits.Children.Add(_digits[i]);
        }
        System.Windows.Automation.AutomationProperties.SetName(digits, "Time");
        _frame.Children.Add(digits);

        _date.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        _date.RenderTransform = new TranslateTransform(0, DateCenterOffset);
        _frame.Children.Add(_date);

        _exit = PomodoroFullscreenView.CreateExitButton(Brushes.White);
        _exit.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
        _frame.Children.Add(_exit);

        SizeChanged += (_, _) => Relayout();
    }

    // One of the four fixed-width digits; index 2 starts the minutes.
    private static TextBlock DigitCell(int index)
    {
        var cell = new TextBlock
        {
            Width = DigitCellWidth, FontSize = DigitSize, FontWeight = FontWeights.ExtraLight, Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            LineHeight = DigitLineHeight, Height = DigitLineHeight,
            Margin = new Thickness(index == 2 ? DigitGap : 0, 0, 0, 0)
        };
        cell.SetResourceReference(TextBlock.FontFamilyProperty, "GeistMono");
        return cell;
    }

    public ClockFullscreenModel? Model { get; private set; }
    public bool ControlsShown => _controlsShown;
    // "09:41", or "9:41" for a one-digit 12-hour hour.
    public string ShownTime => string.Concat(_digits[0].Visibility == Visibility.Visible ? _digits[0].Text : "", _digits[1].Text, ":", _digits[2].Text, _digits[3].Text);
    public string ShownDate => _date.Text;

    public void Apply(ClockFullscreenModel model)
    {
        if (model == Model) return;
        Model = model;
        string h = model.Hours.PadLeft(2);
        _digits[0].Text = h[0].ToString().Trim();
        // A one-digit hour drops its empty cell so the time stays centred.
        _digits[0].Visibility = h[0] == ' ' ? Visibility.Collapsed : Visibility.Visible;
        _digits[1].Text = h[1].ToString();
        _digits[2].Text = model.Minutes[0].ToString();
        _digits[3].Text = model.Minutes[1].ToString();
        _date.Text = model.Date;
    }

    public void SetControlsShown(bool shown, bool animate)
    {
        if (_controlsShown == shown && animate) return;
        _controlsShown = shown;
        _exit.IsHitTestVisible = shown;
        if (animate && PodMotion.Morphs)
            _exit.BeginAnimation(OpacityProperty, new DoubleAnimation(shown ? 1 : 0, TimeSpan.FromMilliseconds(shown ? 160 : 400)));
        else
        {
            _exit.BeginAnimation(OpacityProperty, null);
            _exit.Opacity = shown ? 1 : 0;
        }
    }

    // Same frame as the Pomodoro full screen: the 1440 × 1024 design scaled to fit, edges kept anchored.
    private void Relayout()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double s = Math.Min(w / PomodoroFullscreenView.DesignWidth, h / PomodoroFullscreenView.DesignHeight);
        _scale.ScaleX = _scale.ScaleY = s;
        _frame.Width = w / s;
        _frame.Height = h / s;
    }
}
