using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AgyPet.Native;

namespace AgyPet.Controls;

// Volume boost on the card: on or off for this output, and why it can't work right now, if it can't.
public sealed record MusicBoost(bool On, string? Problem);

// The expanded Music card's output pill (§8.3): 184 × 17, black 16 %, radius 12, padding 2/4, gap 4. A volume_up glyph
// (12), the system volume ("56%", SemiBold 10) and the device name (Medium 10, centred in the rest). Scrolling over it
// changes the device's volume, 2 points per notch; scrolling up unmutes. At the right end, a bolt (22 × 13)
// turns volume boost on: filled black while it's on, and outlined with the reason in place of the device name while it can't work.
public sealed class MusicOutputPill : Border
{
    public const double PillWidth = 184, PillHeight = 17;
    public const int PointsPerNotch = 2;
    private static readonly Brush Fill = Frozen(new SolidColorBrush(Color.FromArgb(41, 0, 0, 0)));
    private static readonly Brush HoverFill = Frozen(new SolidColorBrush(Color.FromArgb(66, 0, 0, 0)));

    private readonly Path _glyph = new() { Width = 12, Height = 12, Stretch = Stretch.Uniform, Fill = Brushes.Black,
        VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    private readonly TextBlock _percent = Label(FontWeights.SemiBold), _device = Label(FontWeights.Medium);
    private readonly ColumnDefinition _volumeColumn = new() { Width = new GridLength(12) }, _percentGap = new() { Width = new GridLength(4) },
        _percentColumn = new() { Width = GridLength.Auto }, _deviceGap = new() { Width = new GridLength(4) };
    private int _wheel;

    public OutputVolume? Volume { get; private set; }
    public string? Device { get; private set; }
    public bool IsMuted => Volume?.Muted == true;
    public string PercentText => _percent.Text;
    public event Action<int>? VolumeChangeRequested;
    private readonly ToggleButton _boost;
    private readonly Path _bolt = new() { Width = 11, Height = 11, Stretch = Stretch.Uniform, Data = MaterialSymbols.Framed(MaterialSymbols.Bolt), IsHitTestVisible = false };
    private readonly Border _boostFill = new() { CornerRadius = new CornerRadius(6.5), BorderBrush = Brushes.Black };
    public ToggleButton BoostButton => _boost;
    public MusicBoost? Boost { get; private set; }
    public string DeviceText => _device.Text;
    public event Action? BoostPressed;

    public MusicOutputPill()
    {
        Width = PillWidth; Height = PillHeight;
        CornerRadius = new CornerRadius(12);
        Padding = new Thickness(4, 2, 4, 2);
        Background = Fill;
        Margin = new Thickness(0, 6, 0, 0);
        _device.TextAlignment = TextAlignment.Center;
        var grid = new Grid();
        foreach (var column in new[] { _volumeColumn, _percentGap, _percentColumn, _deviceGap })
            grid.ColumnDefinitions.Add(column);
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_percent, 2); Grid.SetColumn(_device, 4);
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(_glyph); grid.Children.Add(_percent); grid.Children.Add(_device);
        _boostFill.Child = _bolt;
        var template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        _boost = new ToggleButton { Width = 22, Height = 13, Margin = new Thickness(4, 0, 0, 0), Content = _boostFill, Template = template, Cursor = Cursors.Hand,
            Background = Brushes.Transparent, Visibility = Visibility.Collapsed };
        _boost.Click += (_, e) => { e.Handled = true; BoostPressed?.Invoke(); };
        _boost.IsKeyboardFocusedChanged += (_, _) => ShowBoost();
        _boost.MouseEnter += (_, _) => ShowBoost(); _boost.MouseLeave += (_, _) => ShowBoost();
        Grid.SetColumn(_boost, 5); grid.Children.Add(_boost);
        Child = grid;
        ToolTip = "Scroll to change the volume";
    }

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    private static TextBlock Label(FontWeight weight)
    {
        var text = new TextBlock { FontSize = 10, LineHeight = 13, FontWeight = weight, Foreground = Brushes.Black,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        return text;
    }

    // Shown when either the volume or the device is known; without a volume only the device name is shown.
    public void Apply(OutputVolume? volume, string? device, MusicBoost? boost = null, Brush? surface = null)
    {
        Volume = volume; Device = device; Boost = boost; _surface = surface ?? Brushes.White;
        ShowBoost();
        Visibility = volume == null && string.IsNullOrEmpty(device) ? Visibility.Collapsed : Visibility.Visible;
        bool hasVolume = volume != null;
        _glyph.Data = MaterialSymbols.Framed(volume?.Muted == true ? MaterialSymbols.VolumeOff : MaterialSymbols.VolumeUp);
        _percent.Text = volume == null ? "" : volume.Percent.ToString(CultureInfo.InvariantCulture) + "%";
        foreach (var column in new[] { _volumeColumn, _percentGap })
            column.Width = new GridLength(hasVolume ? (column == _volumeColumn ? 12 : 4) : 0);
        _glyph.Visibility = _percent.Visibility = hasVolume ? Visibility.Visible : Visibility.Collapsed;
        _device.Text = boost?.Problem ?? device ?? "";
        _deviceGap.Width = new GridLength(hasVolume && !string.IsNullOrEmpty(device) ? 4 : 0);
        Cursor = hasVolume ? Cursors.SizeNS : null;
        AutomationProperties.SetName(this, (volume == null ? "" : volume.Muted ? "Volume muted. " : $"Volume {volume.Percent} percent. ")
            + (string.IsNullOrEmpty(device) ? "" : "Playing on " + device + ". ") + (hasVolume ? "Scroll to change." : ""));
    }

    private Brush _surface = Brushes.White;

    private void ShowBoost()
    {
        _boost.Visibility = Boost == null ? Visibility.Collapsed : Visibility.Visible;
        if (Boost is not { } boost) return;
        bool working = boost.On && boost.Problem == null, pointed = _boost.IsMouseOver || _boost.IsKeyboardFocused;
        _boost.IsChecked = boost.On;
        _boostFill.Background = working ? Brushes.Black : Brushes.Transparent;
        _boostFill.BorderThickness = new Thickness(working ? 0 : boost.On || pointed ? 1 : 0);
        _bolt.Fill = working ? _surface : Brushes.Black;
        _bolt.Opacity = working || pointed ? 1 : 0.6;
        _boost.ToolTip = boost.Problem ?? (boost.On ? "Volume boost is on" : "Boost the volume");
        AutomationProperties.SetName(_boost, "Volume boost" + (boost.Problem == null ? "" : ". " + boost.Problem));
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); if (Volume != null) Background = HoverFill; }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); Background = Fill; _wheel = 0; }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (Volume == null) return;
        e.Handled = true;
        _wheel += e.Delta;
        int notches = _wheel / Mouse.MouseWheelDeltaForOneLine;
        if (notches == 0) return;
        _wheel -= notches * Mouse.MouseWheelDeltaForOneLine;
        VolumeChangeRequested?.Invoke(notches * PointsPerNotch);
    }
}
