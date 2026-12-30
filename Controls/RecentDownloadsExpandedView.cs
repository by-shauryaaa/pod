using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Modules.Downloads;
using AgyPet.Utils;

namespace AgyPet.Controls;

// One row in the Recent Downloads expanded view (§3.4):
// Translucent box (0.16 black, radius 6, padding 4, 37 high), file name (12 SemiBold) + size & age (10 SemiBold/Medium).
public sealed class RecentDownloadRowView : DragButton
{
    private readonly TextBlock _nameText = new()
    {
        FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black,
        TextTrimming = TextTrimming.CharacterEllipsis, Height = 16, VerticalAlignment = VerticalAlignment.Top
    };
    private readonly TextBlock _sizeText = new()
    {
        FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black,
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly TextBlock _ageText = new()
    {
        FontSize = 10, FontWeight = FontWeights.Medium, Foreground = Brushes.Black,
        Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center
    };
    public string Path { get; set; } = "";
    public string DisplayName => _nameText.Text;
    public string SizeText => _sizeText.Text;
    public string AgeText => _ageText.Text;

    public RecentDownloadRowView()
    {
        Height = 37;
        Margin = new Thickness(0, 0, 0, 6);
        HorizontalAlignment = HorizontalAlignment.Stretch;
        Padding = new Thickness(0);
        Cursor = Cursors.Hand;
        Focusable = false;

        _nameText.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        _sizeText.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        _ageText.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");

        var detailRow = new StackPanel { Orientation = Orientation.Horizontal, Height = 13 };
        detailRow.Children.Add(_sizeText);
        detailRow.Children.Add(_ageText);

        var stack = new StackPanel { Margin = new Thickness(4) };
        stack.Children.Add(_nameText);
        stack.Children.Add(detailRow);

        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.BackgroundProperty, new SolidColorBrush(PodVisualSpec.TransparentBlackBox));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        borderFactory.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

        Template = new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
        Content = stack;
    }

    public void Apply(string name, string size, string age, string path)
    {
        Path = path;
        _nameText.Text = name;
        _sizeText.Text = size;
        _ageText.Text = age;
        AutomationProperties.SetName(this, $"{name}, {size}, {age}; show in folder, drag to share");
    }
}

// Expanded view for Recent Downloads mini (§3.4):
// Shows up to 3 downloaded files with relative ages, followed by an outlined Open folder button.
public sealed class RecentDownloadsExpandedView : StackPanel
{
    private readonly DownloadsModule _module;
    private readonly StackPanel _rowsPanel = new();
    private readonly TextBlock _emptyText = new()
    {
        Text = "No downloads yet",
        FontSize = 11,
        FontWeight = FontWeights.Medium,
        Foreground = Brushes.Black,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, 10, 0, 10),
        Visibility = Visibility.Collapsed
    };
    private readonly Button _openFolderButton;

    public Button OpenFolderButton => _openFolderButton;
    public IEnumerable<RecentDownloadRowView> Rows => _rowsPanel.Children.OfType<RecentDownloadRowView>();

    public RecentDownloadsExpandedView(DownloadsModule module)
    {
        _module = module;
        _emptyText.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");

        Children.Add(_rowsPanel);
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
        AutomationProperties.SetName(_openFolderButton, "Open Downloads folder");
        _openFolderButton.Click += (_, _) => _module.OpenFolder();
        Children.Add(_openFolderButton);

        Apply();
    }

    public void Apply()
    {
        _rowsPanel.Children.Clear();
        var files = _module.GetRecentDownloads();
        bool privacy = _module.IsDemo ? false : PodPrivacy.Hides(PodPrivacy.Downloads);

        if (files.Count == 0)
        {
            _emptyText.Visibility = Visibility.Visible;
        }
        else
        {
            _emptyText.Visibility = Visibility.Collapsed;
            var now = _module.Services.UtcNow();

            for (int i = 0; i < files.Count; i++)
            {
                var file = files[i];
                string name = privacy ? "File" : file.DisplayName;
                string size = TempFileRules.FormatBytes(file.Bytes);
                string age = TempFileRules.FormatAge(now - file.CreatedUtc);

                var rowView = new RecentDownloadRowView();
                rowView.Apply(name, size, age, file.Path);
                rowView.Click += (_, _) => _module.Services.Reveal(file.Path);
                rowView.DragRequested += () => rowView.Drag(AgyPet.Modules.Screenshots.ScreenshotClipboard.Files([file.Path]));
                _rowsPanel.Children.Add(rowView);
            }
        }
    }

}
