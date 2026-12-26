using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AgyPet.Controls;

// The pieces the drawer's home states are made of: big type, one line of text and pill buttons.
public static class PodHome
{
    public const double Width = PodVisualSpec.CardWidthLarge;
    public const double Padding = 8.0;
    private const double ButtonHeight = 28.0;

    public static TextBlock Giant(string text, double size, int maxLines = 1)
    {
        var block = Text(text, size, FontWeights.Bold);
        block.LineHeight = Math.Round(size * 1.02);
        block.TextWrapping = maxLines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap;
        block.MaxHeight = block.LineHeight * maxLines;
        block.Margin = new Thickness(0, 0, 0, 5);
        return block;
    }

    // One huge line that runs edge to edge; it scrolls only when it doesn't fit and decorative motion is on.
    public static FrameworkElement Marquee(string text)
    {
        const double size = 40, gap = 28, dipsPerSecond = 42;
        var first = Text(text, size, FontWeights.Bold);
        first.TextTrimming = TextTrimming.None;
        first.LineHeight = 44;
        first.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = first.DesiredSize.Width;
        var clip = new Canvas { Height = 44, Margin = new Thickness(-Padding, 0, -Padding, 1), ClipToBounds = true };
        Canvas.SetLeft(first, Padding - 2);
        clip.Children.Add(first);
        AutomationProperties.SetName(clip, text);
        if (width <= Width - 2 * Padding) return clip;
        if (!PodMotion.Decorative)
        {
            first.Width = Width - 2 * Padding + 2;
            first.TextTrimming = TextTrimming.CharacterEllipsis;
            return clip;
        }

        var second = Text(text, size, FontWeights.Bold);
        second.TextTrimming = TextTrimming.None;
        second.LineHeight = 44;
        Canvas.SetLeft(second, Padding - 2 + width + gap);
        clip.Children.Add(second);
        var shift = new TranslateTransform();
        first.RenderTransform = second.RenderTransform = shift;
        var run = new DoubleAnimation(0, -(width + gap), TimeSpan.FromSeconds((width + gap) / dipsPerSecond))
            { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(700) };
        // Costs nothing once the card is closed.
        void Update() => shift.BeginAnimation(TranslateTransform.XProperty, clip.IsVisible ? run : null);
        clip.IsVisibleChanged += (_, _) => Update();
        clip.Unloaded += (_, _) => shift.BeginAnimation(TranslateTransform.XProperty, null);
        return clip;
    }

    public static TextBlock Note(string text)
    {
        var block = Text(text, 13, FontWeights.Medium);
        block.TextWrapping = TextWrapping.Wrap;
        block.LineHeight = 17.5;
        block.MaxHeight = 17.5 * 4;
        block.Margin = new Thickness(2, 0, 2, 0);
        return block;
    }

    // Something you said or wrote, on a darker tint.
    public static FrameworkElement Quote(string text)
    {
        var block = Note(text);
        block.MaxHeight = 17.5 * 5;
        block.Margin = new Thickness(0);
        return new Border { Background = new SolidColorBrush(PodVisualSpec.TransparentBlackBox), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 4, 0, 0), Child = block };
    }

    public static Button Button(string label, Action action, bool filled, Color surface)
    {
        var text = Text(label, 14, FontWeights.SemiBold);
        text.Foreground = filled ? new SolidColorBrush(surface) : Brushes.Black;
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.Margin = new Thickness(8, 0, 8, 1);
        return Pill(text, label, action, filled);
    }

    public static Button Round(Geometry icon, string name, Action action)
    {
        var button = Pill(Icon(icon, 18, Brushes.Black), name, action, filled: false);
        button.Width = ButtonHeight;
        return button;
    }

    // Fixed-width buttons keep their size; the rest share the row.
    public static FrameworkElement Row(params Button[] buttons)
    {
        var row = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        foreach (var button in buttons)
        {
            if (row.Children.Count > 0) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            row.ColumnDefinitions.Add(new ColumnDefinition
                { Width = double.IsNaN(button.Width) ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetColumn(button, row.ColumnDefinitions.Count - 1);
            row.Children.Add(button);
        }
        return row;
    }

    public static TextBlock Small(string text)
    {
        var block = Text(text, 11.5, FontWeights.SemiBold);
        block.Margin = new Thickness(4, 8, 4, 0);
        return block;
    }

    // One line of a list; pressing it copies the whole text, and pointing at it shows it.
    public static Button CopyRow(string text, string detail, Geometry icon, string name, string full, Action action)
    {
        var row = new Grid { Margin = new Thickness(10, 0, 8, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var time = Text(detail, 11, FontWeights.Medium);
        time.Margin = new Thickness(6, 0, 5, 0);
        foreach (var part in new FrameworkElement[] { Text(text.ReplaceLineEndings(" "), 12.5, FontWeights.Medium), time, Icon(icon, 15, Brushes.Black) })
        {
            Grid.SetColumn(part, row.Children.Count);
            row.Children.Add(part);
        }
        var tint = new Border { Background = new SolidColorBrush(PodVisualSpec.TransparentBlackBox), CornerRadius = new CornerRadius(10), Child = row };
        var button = Pill(tint, name, action, filled: false, outline: null);
        button.Height = 28;
        button.Margin = new Thickness(0, 4, 0, 0);
        button.ToolTip = new TextBlock { Text = full, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 };
        return button;
    }

    // Previous, play and next in one grey pill, like the Music card's.
    public static FrameworkElement Transport(Action? previous, Action? play, Action? next)
    {
        var row = new Grid { Height = 36 };
        foreach (double share in new[] { 1.0, 1.2, 1.0 })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        void Add(int column, Geometry icon, string name, Action? action, bool middle)
        {
            var button = Pill(Icon(icon, 21, middle ? Brushes.White : Brushes.Black), name, action ?? (() => { }), middle, middle ? 0 : null);
            button.Height = 36;
            button.IsEnabled = action != null;
            button.Opacity = action != null ? 1 : 0.35;
            Grid.SetColumn(button, column);
            row.Children.Add(button);
        }
        Add(0, MaterialSymbols.FastRewindRounded, "Previous", previous, false);
        Add(1, MaterialSymbols.PlayArrow, "Play", play, true);
        Add(2, MaterialSymbols.FastForwardRounded, "Next", next, false);
        return new Border { Background = new SolidColorBrush(PodVisualSpec.TransparentBlackBox), CornerRadius = new CornerRadius(18),
            Margin = new Thickness(0, 9, 0, 0), Child = row };
    }

    // Short age for the stretched pill: "12 min", "3 h", "2 d".
    public static string ShortAge(TimeSpan age) => age.TotalMinutes < 1 ? "now"
        : age.TotalHours < 1 ? $"{(int)age.TotalMinutes} min"
        : age.TotalDays < 1 ? $"{(int)age.TotalHours} h" : $"{(int)age.TotalDays} d";

    internal static TextBlock Text(string text, double size, FontWeight weight)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, Foreground = Brushes.Black,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
        block.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        return block;
    }

    internal static System.Windows.Shapes.Path Icon(Geometry data, double size, Brush fill) =>
        new() { Data = MaterialSymbols.Framed(data), Width = size, Height = size, Stretch = Stretch.Uniform, Fill = fill,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    // outline: null draws none for an unfilled pill inside another surface.
    private static Button Pill(FrameworkElement content, string name, Action action, bool filled, double? outline = 1.4)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(18));
        border.SetValue(Border.BackgroundProperty, filled ? Brushes.Black : Brushes.Transparent);
        border.SetValue(Border.BorderBrushProperty, Brushes.Black);
        border.SetValue(Border.BorderThicknessProperty, new Thickness(filled ? 0 : outline ?? 0));
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var button = new Button { Content = content, Height = ButtonHeight, Cursor = Cursors.Hand, Focusable = false,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = border } };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        return button;
    }
}
