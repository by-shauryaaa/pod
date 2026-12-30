using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AgyPet.Modules.Screenshots;
using AgyPet.Utils;

namespace AgyPet.Controls;

// Expanded view for the Recent Screenshots mini (§2.2):
// Shows up to 3 newest screenshots stacked vertically, followed by an outlined Open folder button.
public sealed class RecentScreenshotsExpandedView : StackPanel
{
    private readonly ScreenshotsModule _module;
    private readonly StackPanel _tilesPanel = new();
    private readonly TextBlock _emptyText = new()
    {
        Text = "No screenshots yet",
        FontSize = 11,
        FontWeight = FontWeights.Medium,
        Foreground = Brushes.Black,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, 10, 0, 10),
        Visibility = Visibility.Collapsed
    };
    private readonly Button _openFolderButton;
    private readonly Dictionary<string, BitmapSource> _thumbnailCache = new(StringComparer.OrdinalIgnoreCase);

    public Button OpenFolderButton => _openFolderButton;
    public IReadOnlyList<ScreenshotTile> Tiles => _tilesPanel.Children.OfType<ScreenshotTile>().ToList();

    public RecentScreenshotsExpandedView(ScreenshotsModule module)
    {
        _module = module;
        _emptyText.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");

        Children.Add(_tilesPanel);
        Children.Add(_emptyText);

        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.BorderBrushProperty, Brushes.Black);
        borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        borderFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        borderFactory.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

        var label = new TextBlock
        {
            Text = "Open folder",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.Black,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        label.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");

        _openFolderButton = new Button
        {
            Content = label,
            Height = 24,
            Cursor = Cursors.Hand,
            Focusable = false,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = borderFactory },
            Margin = new Thickness(0, 0, 0, 0)
        };
        AutomationProperties.SetName(_openFolderButton, "Open Screenshots folder");
        _openFolderButton.Click += (_, _) => _module.OpenFolder();
        Children.Add(_openFolderButton);

        Apply();
    }

    public void Apply()
    {
        _tilesPanel.Children.Clear();
        var paths = _module.GetRecentScreenshotPaths();
        bool privacy = _module.IsDemo ? false : PodPrivacy.Hides(PodPrivacy.Screenshots);

        if (paths.Count == 0)
        {
            _emptyText.Visibility = Visibility.Visible;
        }
        else
        {
            _emptyText.Visibility = Visibility.Collapsed;
            for (int i = 0; i < paths.Count; i++)
            {
                string path = paths[i];
                var tile = new ScreenshotTile
                {
                    Height = 48,
                    Margin = new Thickness(0, 0, 0, 6),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };

                BitmapSource? thumbnail = null;
                if (!privacy)
                {
                    if (!_thumbnailCache.TryGetValue(path, out thumbnail))
                    {
                        if (_module.IsDemo)
                            thumbnail = ScreenshotsModule.DemoImage(i);
                        else
                        {
                            // Off the UI thread, so opening never waits for large pictures.
                            var decoding = _module.Services.Background(() => _module.Services.Decode(path));
                            if (!decoding.IsCompleted) _ = FillWhenDecoded(tile, path, decoding);
                            else if (decoding.Result is { } decoded) _thumbnailCache[path] = thumbnail = decoded.Thumbnail;
                        }
                    }
                }

                tile.Apply(thumbnail, 8, privacy, ScreenshotsModule.Surface, 0, fade: false);
                tile.Click += (_, _) => _module.Services.OpenImage(path);
                tile.DragRequested += () => tile.Drag(ScreenshotClipboard.Files([path]));
                _tilesPanel.Children.Add(tile);
            }
        }
    }

    private async System.Threading.Tasks.Task FillWhenDecoded(ScreenshotTile tile, string path, System.Threading.Tasks.Task<ScreenshotImage?> decoding)
    {
        if (await decoding is not { } decoded) return;
        _thumbnailCache[path] = decoded.Thumbnail;
        tile.Apply(decoded.Thumbnail, 8, false, ScreenshotsModule.Surface, 0, fade: false);
    }

}
