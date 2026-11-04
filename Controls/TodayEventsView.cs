using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AgyPet.Modules.Calendar;

namespace AgyPet.Controls;

public sealed class TodayEventsView : StackPanel
{
    private readonly Action<string> _more;
    private readonly Action<string> _join;
    private readonly Action _openCalendar;
    private readonly List<Button> _rowButtons = new();
    private Button? _openCalendarButton;

    public IReadOnlyList<Button> RowButtons => _rowButtons;
    public Button? OpenCalendarButton => _openCalendarButton;
    public Button? JoinButton { get; private set; }

    public TodayEventsView(Action<string> more, Action<string> join, Action openCalendar)
    {
        _more = more;
        _join = join;
        _openCalendar = openCalendar;
        Orientation = Orientation.Vertical;
        HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    public void Apply(TodayEventsModel model)
    {
        Children.Clear();
        _rowButtons.Clear();

        if (model.Rows.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = model.Header.Contains("No events") ? "No events today" : "Nothing else today",
                FontSize = 10,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.Black,
                LineHeight = 13,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 2)
            };
            empty.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
            Children.Add(empty);
        }
        else
        {
            bool first = true;
            foreach (var row in model.Rows)
            {
                var rowButton = CreateRowButton(row);
                if (!first) rowButton.Margin = new Thickness(0, 6, 0, 0);
                first = false;
                _rowButtons.Add(rowButton);
                Children.Add(rowButton);
            }
        }

        var openBtn = CreateOpenCalendarButton();
        openBtn.Margin = new Thickness(0, 6, 0, 0);
        _openCalendarButton = openBtn;
        Children.Add(openBtn);
    }

    private Button CreateRowButton(TodayEventRowModel row)
    {
        double height = row.IsJoinable ? 54 : 38;
        Brush foreground = row.IsHighlighted ? Brushes.White : Brushes.Black;
        Brush background = row.IsHighlighted ? Brushes.Black : new SolidColorBrush(PodVisualSpec.TransparentBlackBox);

        var border = new Border
        {
            Height = height,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(4),
            Background = background
        };

        var contentStack = new StackPanel { Orientation = Orientation.Vertical };

        // Line 1: time, calendar name, swatch (right)
        var line1 = new DockPanel { Height = 13, LastChildFill = true };

        var swatch = new Border
        {
            Width = 8,
            Height = 8,
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Black,
            Background = new SolidColorBrush(row.SwatchColor),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0)
        };
        DockPanel.SetDock(swatch, Dock.Right);
        line1.Children.Add(swatch);

        var timeText = new TextBlock
        {
            Text = row.TimeText,
            FontSize = 10,
            FontWeight = FontWeights.Medium,
            Foreground = foreground,
            LineHeight = 13,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            VerticalAlignment = VerticalAlignment.Center
        };
        timeText.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        DockPanel.SetDock(timeText, Dock.Left);
        line1.Children.Add(timeText);

        var calText = new TextBlock
        {
            Text = row.CalendarName,
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = foreground,
            LineHeight = 13,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 4, 0)
        };
        calText.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        line1.Children.Add(calText);

        contentStack.Children.Add(line1);

        // Line 2: title
        var titleText = new TextBlock
        {
            Text = row.Title,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = foreground,
            LineHeight = 16,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0)
        };
        titleText.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        contentStack.Children.Add(titleText);

        // Line 3: Join now pill (if joinable)
        if (row.IsJoinable)
        {
            var joinBorder = new Border
            {
                Height = 15,
                CornerRadius = new CornerRadius(7.5),
                Background = Brushes.White,
                Padding = new Thickness(6, 0, 6, 0)
            };
            var joinLabel = new TextBlock
            {
                Text = "Join now",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.Black,
                LineHeight = 13,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            joinLabel.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
            joinBorder.Child = joinLabel;

            var joinButton = new Button
            {
                Content = joinBorder,
                Height = 15,
                Cursor = Cursors.Hand,
                Focusable = false,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 1, 0, 0),
                Template = CreateTransparentTemplate()
            };
            AutomationProperties.SetName(joinButton, "Join now");
            JoinButton = joinButton;
            joinButton.Click += (_, e) =>
            {
                e.Handled = true;
                _join(row.InstanceKey);
            };
            contentStack.Children.Add(joinButton);
        }

        border.Child = contentStack;

        var rowButton = new Button
        {
            Content = border,
            Height = height,
            Cursor = Cursors.Hand,
            Focusable = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Template = CreateTransparentTemplate()
        };
        AutomationProperties.SetName(rowButton, $"{row.Title}, {row.TimeText}, {row.CalendarName}");
        rowButton.Click += (_, _) => _more(row.InstanceKey);
        return rowButton;
    }

    private Button CreateOpenCalendarButton()
    {
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetValue(Border.BorderBrushProperty, Brushes.Black);
        borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
        borderFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        borderFactory.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));

        var label = new TextBlock
        {
            Text = "Open Calendar",
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.Black,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        label.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");

        var button = new Button
        {
            Content = label,
            Height = 24,
            Cursor = Cursors.Hand,
            Focusable = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = borderFactory }
        };
        AutomationProperties.SetName(button, "Open Calendar");
        button.Click += (_, _) => _openCalendar();
        return button;
    }

    private static ControlTemplate CreateTransparentTemplate()
    {
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        return new ControlTemplate(typeof(Button)) { VisualTree = presenter };
    }
}
