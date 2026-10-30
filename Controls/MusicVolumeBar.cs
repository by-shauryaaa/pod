using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AgyPet.Native;

namespace AgyPet.Controls;

public sealed class MusicVolumeBar : Grid
{
    public const double BarWidth = 72;
    public const double BarHeight = 22;

    private static readonly Brush RestBrush = Frozen(new SolidColorBrush(Color.FromArgb(102, 0, 0, 0)));
    private static readonly Brush FilledBrush = Brushes.Black;

    private readonly Border _filledSegment = new();
    private readonly Border _restSegment = new();
    private readonly TextBlock _label = new();
    private readonly Path _mutedGlyph = new()
    {
        Data = MaterialSymbols.VolumeOff,
        Fill = Brushes.White,
        Width = 16,
        Height = 16,
        Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(6, 0, 0, 0),
        IsHitTestVisible = false
    };

    private OutputVolume? _volume;
    private int _wheelDeltaAccumulator;

    public OutputVolume? Volume => _volume;
    public double FilledWidth => _filledSegment.Width;
    public double RestWidth => _restSegment.Width;
    public bool LabelInFilled => _filledSegment.Child == _label;
    public bool IsMuted => _volume?.Muted == true;

    public event Action<int>? VolumeChangeRequested;

    public MusicVolumeBar()
    {
        Width = BarWidth;
        Height = BarHeight;
        Cursor = Cursors.Hand;
        Focusable = true;

        _label.Foreground = Brushes.White;
        _label.FontFamily = TryFindResource("Geist") as FontFamily ?? new FontFamily("Segoe UI");
        _label.FontWeight = FontWeights.Bold;
        _label.FontSize = 12;
        _label.LineHeight = 16;
        _label.VerticalAlignment = VerticalAlignment.Center;
        _label.IsHitTestVisible = false;

        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(_filledSegment, 0);
        Grid.SetColumn(_restSegment, 2);

        Children.Add(_filledSegment);
        Children.Add(_restSegment);

        Apply(null);
    }

    private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }

    public void Apply(OutputVolume? volume)
    {
        _volume = volume;
        _filledSegment.Child = null;
        _restSegment.Child = null;

        if (volume == null)
        {
            _filledSegment.Visibility = Visibility.Collapsed;
            _restSegment.Visibility = Visibility.Visible;
            _restSegment.Width = BarWidth;
            _restSegment.Height = BarHeight;
            _restSegment.Background = RestBrush;
            _restSegment.CornerRadius = new CornerRadius(12);
            ColumnDefinitions[1].Width = new GridLength(0);
            AutomationProperties.SetName(this, "Volume unknown");
            return;
        }

        if (volume.Muted)
        {
            _filledSegment.Visibility = Visibility.Collapsed;
            _restSegment.Visibility = Visibility.Visible;
            _restSegment.Width = BarWidth;
            _restSegment.Height = BarHeight;
            _restSegment.Background = RestBrush;
            _restSegment.CornerRadius = new CornerRadius(12);
            _restSegment.Child = _mutedGlyph;
            ColumnDefinitions[1].Width = new GridLength(0);
            AutomationProperties.SetName(this, "Muted. Scroll up to unmute.");
            return;
        }

        int percent = Math.Clamp(volume.Percent, 0, 100);
        _label.Text = percent.ToString();

        if (percent == 100)
        {
            _filledSegment.Visibility = Visibility.Visible;
            _filledSegment.Width = BarWidth;
            _filledSegment.Height = BarHeight;
            _filledSegment.Background = FilledBrush;
            _filledSegment.CornerRadius = new CornerRadius(12);
            _label.HorizontalAlignment = HorizontalAlignment.Left;
            _label.Margin = new Thickness(4, 0, 0, 0);
            _filledSegment.Child = _label;

            _restSegment.Visibility = Visibility.Collapsed;
            _restSegment.Width = 0;
            ColumnDefinitions[1].Width = new GridLength(0);
        }
        else if (percent == 0)
        {
            _filledSegment.Visibility = Visibility.Collapsed;
            _filledSegment.Width = 0;

            _restSegment.Visibility = Visibility.Visible;
            _restSegment.Width = BarWidth;
            _restSegment.Height = BarHeight;
            _restSegment.Background = RestBrush;
            _restSegment.CornerRadius = new CornerRadius(12);
            _label.HorizontalAlignment = HorizontalAlignment.Right;
            _label.Margin = new Thickness(0, 0, 6, 0);
            _restSegment.Child = _label;

            ColumnDefinitions[1].Width = new GridLength(0);
        }
        else
        {
            double filledWidth = Math.Round((BarWidth - 1) * percent / 100.0);
            double restWidth = (BarWidth - 1) - filledWidth;

            _filledSegment.Visibility = Visibility.Visible;
            _filledSegment.Width = filledWidth;
            _filledSegment.Height = BarHeight;
            _filledSegment.Background = FilledBrush;
            _filledSegment.CornerRadius = new CornerRadius(12, 4, 4, 12);

            _restSegment.Visibility = Visibility.Visible;
            _restSegment.Width = restWidth;
            _restSegment.Height = BarHeight;
            _restSegment.Background = RestBrush;
            _restSegment.CornerRadius = new CornerRadius(4, 12, 12, 4);

            ColumnDefinitions[1].Width = new GridLength(1);

            if (filledWidth >= restWidth)
            {
                _label.HorizontalAlignment = HorizontalAlignment.Left;
                _label.Margin = new Thickness(4, 0, 0, 0);
                _filledSegment.Child = _label;
            }
            else
            {
                _label.HorizontalAlignment = HorizontalAlignment.Right;
                _label.Margin = new Thickness(0, 0, 6, 0);
                _restSegment.Child = _label;
            }
        }

        AutomationProperties.SetName(this, $"Volume {percent} percent. Scroll to change.");
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (_volume == null) return;

        _wheelDeltaAccumulator += e.Delta;
        int steps = _wheelDeltaAccumulator / 120;
        if (steps != 0)
        {
            _wheelDeltaAccumulator -= steps * 120;
            int deltaPoints = steps * 2;
            VolumeChangeRequested?.Invoke(deltaPoints);
        }
        e.Handled = true;
    }
}
