using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AgyPet.Modules.Downloads;

namespace AgyPet.Controls;

public sealed class DownloadsCardView : Grid
{
    private readonly Grid _normal = new();
    private readonly StackPanel _expanded = new();
    private readonly ProgressRing _normalRing = new(), _expandedRing = new();
    private readonly TextBlock _subtitle = Text("PodSubtitleStyle", 13), _title = Text("PodTitleStyle", 16),
        _headerStatus = Text("PodBodyTextStyle", 13), _headerTitle = Text("PodSubtitleStyle", 13, "Downloads");
    private readonly StackPanel _rows = new();
    private readonly TextBlock _more = Text("PodBodyTextStyle", 13);
    private readonly Dictionary<(string Text, double Width, double Dpi), string> _trimCache = new();
    private string _rowSignature = "";
    public event Action<string>? RowPressed;
    public event Action? OpenFolderPressed;
    public ProgressRing NormalRing => _normalRing;
    public string Subtitle => _subtitle.Text;
    public string Title => _title.Text;

    public DownloadsCardView()
    {
        _normal.Margin = PodVisualSpec.CollapsedPadding;
        Typography.SetNumeralAlignment(_subtitle, FontNumeralAlignment.Tabular);
        Typography.SetNumeralAlignment(_title, FontNumeralAlignment.Tabular);
        _normal.Children.Add(Header(_normalRing, _subtitle, _title, 30));
        _expanded.Margin = PodVisualSpec.ExpandedPadding;
        _expanded.Children.Add(Header(_expandedRing, _headerTitle, _headerStatus, 26));
        _rows.Margin = new Thickness(0, 6, 0, 0);
        _expanded.Children.Add(_rows);
        _more.Margin = new Thickness(0, 0, 0, 6);
        _expanded.Children.Add(_more);
        var open = new Button { Content = "Open folder", Height = 24 };
        open.SetResourceReference(StyleProperty, "PodSecondaryButtonStyle");
        AutomationProperties.SetName(open, "Open Downloads folder");
        open.Click += (_, _) => OpenFolderPressed?.Invoke();
        _expanded.Children.Add(open);
        Children.Add(_normal); Children.Add(_expanded);
    }
    private static TextBlock Text(string style, double height, string text = "")
    {
        var value = new TextBlock { Text = text, Height = height, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = null };
        value.SetResourceReference(StyleProperty, style);
        return value;
    }
    private static Grid Header(ProgressRing ring, TextBlock first, TextBlock second, double height)
    {
        var grid = new Grid { Height = height };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        ring.VerticalAlignment = height == 26 ? VerticalAlignment.Top : VerticalAlignment.Center;
        if (height == 26) ring.Margin = new Thickness(0, 1, 0, 0);
        grid.Children.Add(ring);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        first.Margin = new Thickness(0, 0, 0, height == 30 ? 1 : 0);
        stack.Children.Add(first); stack.Children.Add(second); Grid.SetColumn(stack, 2); grid.Children.Add(stack);
        return grid;
    }
    public void Apply(DownloadSnapshot snapshot, bool expanded, bool privacy)
    {
        _normal.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        _expanded.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        int count = snapshot.LiveCount;
        bool done = snapshot.Form == DownloadForm.Finished, paused = snapshot.Form == DownloadForm.Paused;
        string speed = snapshot.Speed >= 1024 ? TempFileRules.FormatBytes(snapshot.Speed, true) : "Starting";
        _subtitle.Text = done ? "Done" : count > 1 ? $"{count} files" : paused ? "Paused" : speed;
        _title.Text = done && snapshot.Rows.Count > 1 ? $"{snapshot.Rows.Count} files" : count > 1
            ? paused ? "Paused" : speed : TempFileRules.FormatBytes(snapshot.Bytes);
        FitNumber(_subtitle, 52); FitNumber(_title, 52);
        _headerStatus.Text = done ? "Done" : paused ? $"{count} paused" : $"{count} active";
        _headerTitle.Text = Measure("Downloads", _headerTitle) <= 50 ? "Downloads" : "Files";
        string description = done ? "Done" : paused ? "Paused" : "Downloading";
        description += $", {TempFileRules.FormatBytes(snapshot.Bytes)}";
        if (snapshot.Form == DownloadForm.Active) description += $", {speed}";
        foreach (var ring in new[] { _normalRing, _expandedRing })
        {
            ring.Apply(snapshot.ActivityStep % 12 * 30, done ? 360 : 90, paused ? .4 : 1, done);
            AutomationProperties.SetName(ring, description);
        }
        string signature = string.Join(';', snapshot.Rows.Select((r, i) => $"{r.Id}:{(privacy ? i.ToString() : r.DisplayName)}:{r.State}"));
        if (signature != _rowSignature)
        {
            _rowSignature = signature; _rows.Children.Clear();
            foreach (var row in snapshot.Rows.Take(4))
            {
                var stack = new StackPanel();
                stack.Children.Add(Text("PodBodyTextStyle", 13)); stack.Children.Add(Text("PodBodyTextStyle", 13));
                var button = new Button { Content = stack, Height = 26, Margin = new Thickness(0, 0, 0, 6),
                    Padding = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand };
                var border = new FrameworkElementFactory(typeof(Border)); border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
                border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
                button.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
                button.Click += (_, _) => RowPressed?.Invoke(row.Id); _rows.Children.Add(button);
            }
        }
        for (int i = 0; i < _rows.Children.Count; i++)
        {
            var row = snapshot.Rows[i]; var button = (Button)_rows.Children[i]; var stack = (StackPanel)button.Content;
            string name = privacy ? $"File {i + 1}" : row.DisplayName;
            var file = (TextBlock)stack.Children[0]; file.TextTrimming = TextTrimming.None;
            file.Text = MiddleEllipsis(name, 82, file);
            button.ToolTip = privacy ? null : row.DisplayName;
            AutomationProperties.SetName(button, name + (row.State == DownloadState.Completed ? ", show in folder" : ", open folder"));
            var info = (TextBlock)stack.Children[1];
            string bytes = TempFileRules.FormatBytes(row.Bytes);
            string rate = row.Speed >= 1024 ? TempFileRules.FormatBytes(row.Speed, true) : "Starting";
            info.Text = row.State == DownloadState.Completed ? "Done · " + bytes : row.State == DownloadState.Paused ? "Paused · " + bytes : bytes + " · " + rate;
            if (Measure(info.Text, info) > 82) info.Text = row.State == DownloadState.Completed ? "Done" : row.State == DownloadState.Paused ? "Paused" : rate;
        }
        _more.Text = $"+{Math.Max(0, snapshot.Rows.Count - 4)} more";
        _more.Visibility = snapshot.Rows.Count > 4 ? Visibility.Visible : Visibility.Collapsed;
    }
    private double Measure(string text, TextBlock like) => new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch), like.FontSize, Brushes.Black,
        null, TextFormattingMode.Display, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
    private void FitNumber(TextBlock text, double width)
    {
        if (Measure(text.Text, text) <= width) return;
        int dot = text.Text.IndexOf('.'), space = text.Text.IndexOf(' ');
        if (dot >= 0 && space > dot) text.Text = text.Text[..dot] + text.Text[space..];
    }
    public string MiddleEllipsis(string text, double width, TextBlock? style = null)
    {
        style ??= _headerStatus;
        var key = (text, width, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (_trimCache.TryGetValue(key, out string? cached)) return cached;
        string result = text;
        if (Measure(text, style) > width)
        {
            string extension = Path.GetExtension(text), stem = text[..(text.Length - extension.Length)];
            int n = stem.Length;
            do { n--; result = stem[..Math.Max(0, n)] + "…" + extension; } while (n > 0 && Measure(result, style) > width);
        }
        if (_trimCache.Count >= 256) _trimCache.Clear();
        _trimCache[key] = result; return result;
    }
}
