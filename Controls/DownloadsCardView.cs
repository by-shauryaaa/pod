using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Modules.Downloads;

namespace AgyPet.Controls;

// Downloads card (M = 150). Rebuilt per docs/standard-mods-plan.md §3.2, §3.3.
public sealed class DownloadsCardView : Grid
{
    // No fixed height: the 30-high header plus the padding is exactly the 40-high card.
    private readonly Grid _normal = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly StackPanel _expanded = new() { Margin = PodVisualSpec.ExpandedPadding };

    private readonly System.Windows.Shapes.Path _normalIcon = new()
    {
        Width = 16, Height = 16, Stretch = Stretch.Uniform, Fill = Brushes.Black,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };
    private readonly System.Windows.Shapes.Path _expandedIcon = new()
    {
        Width = 16, Height = 16, Stretch = Stretch.Uniform, Fill = Brushes.Black,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };

    private readonly TextBlock _normalTitle = TitleText(), _expandedTitle = TitleText();
    private readonly TextBlock _normalSubtitle = SubtitleText(), _expandedSubtitle = SubtitleText();
    private readonly StackPanel _rows = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button _openFolderButton;
    private readonly Dictionary<(string Text, double Width, double Dpi), string> _trimCache = new();

    private string _subtitleText = "";
    private string _titleText = "";
    private string? _finishedPath;
    private Point? _pressedAt;

    public event Action<string>? RowPressed;
    public event Action? OpenFolderPressed;

    public string Title => _titleText;
    public string Subtitle => _subtitleText;
    public FrameworkElement NormalTitleText => _normalTitle;
    public FrameworkElement NormalSubtitleText => _normalSubtitle;
    public Geometry NormalIcon => _normalIcon.Data;
    public Geometry ExpandedIcon => _expandedIcon.Data;
    public Button OpenFolderButton => _openFolderButton;

    public DownloadsCardView()
    {
        _normal.Margin = PodVisualSpec.CollapsedPadding;
        _normal.Children.Add(CreateHeaderGrid(_normalIcon, _normalTitle, _normalSubtitle));

        _expanded.Children.Add(CreateHeaderGrid(_expandedIcon, _expandedTitle, _expandedSubtitle));
        _expanded.Children.Add(_rows);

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
            Margin = new Thickness(0, 6, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(_openFolderButton, "Open Downloads folder");
        _openFolderButton.Click += (_, _) => OpenFolderPressed?.Invoke();
        _expanded.Children.Add(_openFolderButton);

        Children.Add(_normal);
        Children.Add(_expanded);
    }

    private static Grid CreateHeaderGrid(System.Windows.Shapes.Path icon, TextBlock title, TextBlock subtitle)
    {
        var grid = new Grid { Height = 30, VerticalAlignment = VerticalAlignment.Center };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        grid.Children.Add(icon);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(title);
        textStack.Children.Add(subtitle);
        Grid.SetColumn(textStack, 2);
        grid.Children.Add(textStack);

        return grid;
    }

    private static TextBlock TitleText()
    {
        var tb = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            LineHeight = 16,
            Foreground = Brushes.Black,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Height = 16
        };
        tb.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        return tb;
    }

    private static TextBlock SubtitleText()
    {
        var tb = new TextBlock
        {
            FontSize = 10,
            Height = 13,
            Foreground = Brushes.Black,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        tb.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        return tb;
    }

    public void Apply(DownloadSnapshot snapshot, bool expanded, bool privacy)
    {
        _normal.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        _expanded.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;

        bool done = snapshot.Form == DownloadForm.Finished;
        bool paused = snapshot.Form == DownloadForm.Paused;
        int liveCount = snapshot.LiveCount;

        var iconData = done ? MaterialSymbols.DownloadDone : MaterialSymbols.ArrowDownward;
        _normalIcon.Data = _expandedIcon.Data = iconData;

        var newest = snapshot.Rows.FirstOrDefault();
        string rawTitle;
        string sizeStr = TempFileRules.FormatBytes(snapshot.Bytes);
        string detailStr;

        if (privacy)
        {
            rawTitle = done ? "Download finished" : "Downloading";
            detailStr = done ? "" : paused ? "Paused" : snapshot.Speed >= 1024 ? TempFileRules.FormatBytes(snapshot.Speed, true) : "Starting";
        }
        else if (done)
        {
            if (snapshot.Rows.Count > 1)
            {
                rawTitle = $"{snapshot.Rows.Count} files";
                detailStr = "";
            }
            else
            {
                rawTitle = newest?.DisplayName ?? "File";
                detailStr = newest?.Duration != null ? TempFileRules.FormatDuration(newest.Duration.Value) : "";
            }
        }
        else if (paused)
        {
            rawTitle = newest?.DisplayName ?? "File";
            detailStr = "Paused";
        }
        else if (liveCount > 1)
        {
            rawTitle = newest?.DisplayName ?? "File";
            sizeStr = $"{liveCount} files";
            detailStr = snapshot.Speed >= 1024 ? TempFileRules.FormatBytes(snapshot.Speed, true) : "Paused";
        }
        else
        {
            rawTitle = newest?.DisplayName ?? "File";
            detailStr = snapshot.Speed >= 1024 ? TempFileRules.FormatBytes(snapshot.Speed, true) : "Starting";
        }

        string title = MiddleEllipsis(rawTitle, 102, _normalTitle);
        _titleText = title;
        _normalTitle.Text = _expandedTitle.Text = title;

        _subtitleText = string.IsNullOrEmpty(detailStr) ? sizeStr : $"{sizeStr}  {detailStr}";
        ApplyFormattedSubtitle(_normalSubtitle, sizeStr, detailStr);
        ApplyFormattedSubtitle(_expandedSubtitle, sizeStr, detailStr);

        _finishedPath = done && newest != null && newest.FinalPath != null && File.Exists(newest.FinalPath)
            ? newest.FinalPath
            : null;

        // Several downloads: list them in expanded view
        _rows.Children.Clear();
        if (expanded && snapshot.Rows.Count > 1 && !done)
        {
            _rows.Visibility = Visibility.Visible;
            foreach (var row in snapshot.Rows.Take(3))
            {
                var rowBorder = new Border
                {
                    Background = new SolidColorBrush(PodVisualSpec.TransparentBlackBox),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(4),
                    Margin = new Thickness(0, 0, 0, 4),
                    Cursor = Cursors.Hand
                };
                string rowId = row.Id;
                rowBorder.MouseLeftButtonUp += (_, _) => RowPressed?.Invoke(rowId);
                var stack = new StackPanel();
                var nameTb = new TextBlock
                {
                    Text = privacy ? "File" : row.DisplayName,
                    FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                nameTb.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");

                var subTb = new TextBlock
                {
                    Text = $"{TempFileRules.FormatBytes(row.Bytes)}  {(row.State == DownloadState.Paused ? "Paused" : TempFileRules.FormatBytes(row.Speed, true))}",
                    FontSize = 10, Foreground = Brushes.Black
                };
                subTb.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");

                stack.Children.Add(nameTb);
                stack.Children.Add(subTb);
                rowBorder.Child = stack;
                _rows.Children.Add(rowBorder);
            }
        }
        else
        {
            _rows.Visibility = Visibility.Collapsed;
        }
    }

    private static void ApplyFormattedSubtitle(TextBlock target, string size, string detail)
    {
        target.Inlines.Clear();
        target.Inlines.Add(new Run(size) { FontWeight = FontWeights.SemiBold });
        if (!string.IsNullOrEmpty(detail))
        {
            target.Inlines.Add(new Run("  " + detail) { FontWeight = FontWeights.Medium });
        }
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _pressedAt = e.GetPosition(this);
        base.OnPreviewMouseLeftButtonDown(e);
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _pressedAt = null;
        base.OnPreviewMouseLeftButtonUp(e);
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (_pressedAt is not { } start || e.LeftButton != MouseButtonState.Pressed || _finishedPath == null) return;
        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _pressedAt = null;
        ReleaseMouseCapture();
        try
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { _finishedPath });
            DragDrop.DoDragDrop(this, data, DragDropEffects.Copy);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException) { }
    }

    public string MiddleEllipsis(string text, double width, TextBlock? style = null)
    {
        style ??= _normalTitle;
        var key = (text, width, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (_trimCache.TryGetValue(key, out string? cached)) return cached;
        string result = text;
        if (Measure(text, style) > width)
        {
            string extension = Path.GetExtension(text), stem = text[..(text.Length - extension.Length)];
            int n = stem.Length;
            do { n--; result = stem[..Math.Max(0, n)].TrimEnd(' ', '.', '-', '_') + "…" + extension; } while (n > 0 && Measure(result, style) > width);
        }
        if (_trimCache.Count >= 256) _trimCache.Clear();
        _trimCache[key] = result; return result;
    }

    private double Measure(string text, TextBlock like) => new FormattedText(
        text,
        CultureInfo.InvariantCulture,
        FlowDirection.LeftToRight,
        new Typeface(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch),
        like.FontSize,
        Brushes.Black,
        null,
        TextFormattingMode.Display,
        VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
}
