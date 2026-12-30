using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Modules.Dictation;

namespace AgyPet.Controls;

// The percentage, a bar and how much is left. It follows the download by itself, so the Cancel button under it is never replaced mid-click.
public sealed class DownloadProgressView : StackPanel
{
    private readonly ModelDownload _download;
    private readonly TextBlock _big = PodHome.Giant("", 34, font: "Allo"), _note = PodHome.Note("", "Allo");
    private readonly ScaleTransform _filled = new(0, 1);

    public DownloadProgressView(ModelDownload download)
    {
        _download = download;
        Children.Add(_big);
        Children.Add(Bar(_filled, Brushes.Black, new SolidColorBrush(PodVisualSpec.TransparentBlackBox), new Thickness(0, 2, 0, 7)));
        Children.Add(_note);
        Loaded += (_, _) => { _download.Changed += Update; Update(); };
        Unloaded += (_, _) => _download.Changed -= Update;
        Update();
    }

    public static FrameworkElement Bar(ScaleTransform filled, Brush ink, Brush track, Thickness margin) => new Border
    {
        Height = 8, CornerRadius = new CornerRadius(4), Background = track, Margin = margin,
        // Rounded only at the outside, so a bar that has just begun isn't squashed.
        Child = new Border { Background = ink, CornerRadius = new CornerRadius(4), RenderTransform = filled }
    };

    private void Update()
    {
        bool checking = _download.State == ModelState.Checking;
        _big.Text = checking ? "Checking" : $"{_download.Percent}%";
        _filled.ScaleX = _download.Percent / 100.0;
        _note.Text = DictationModule.Describe(_download).Detail;
        AutomationProperties.SetName(this, $"{_big.Text}, {_note.Text}");
    }
}
