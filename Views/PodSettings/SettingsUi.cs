using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Minis;

namespace AgyPet.Views.PodSettings;

public sealed record ModInfo(string Id, string Name, string Description, Color Color, Geometry Icon);

public static class SettingsUi
{
    private static FontFamily GeistFont
    {
        get
        {
            if (Application.Current != null && Application.Current.TryFindResource("Geist") is FontFamily ff)
            {
                return ff;
            }
            return new FontFamily("Geist, Segoe UI");
        }
    }

    public static TextBlock CreateTextBlock(string text, double fontSize, FontWeight weight, string brushKey)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            FontWeight = weight,
            FontFamily = GeistFont
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return tb;
    }

    public static StackPanel Page(string title, string? subtitle, UIElement? trailing = null)
    {
        var stack = new StackPanel
        {
            Margin = new Thickness(26, 22, 26, 24)
        };

        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleTb = CreateTextBlock(title, 24, FontWeights.Bold, "Ps.Text");
        titleStack.Children.Add(titleTb);

        if (!string.IsNullOrEmpty(subtitle))
        {
            var subtitleTb = CreateTextBlock(subtitle, 13, FontWeights.Medium, "Ps.TextSecondary");
            subtitleTb.Margin = new Thickness(0, 4, 0, 0);
            subtitleTb.TextWrapping = TextWrapping.Wrap;
            titleStack.Children.Add(subtitleTb);
        }

        Grid.SetColumn(titleStack, 0);
        headerGrid.Children.Add(titleStack);

        if (trailing != null)
        {
            Grid.SetColumn(trailing, 1);
            trailing.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            headerGrid.Children.Add(trailing);
        }

        stack.Children.Add(headerGrid);
        return stack;
    }

    public static (Grid Container, StackPanel Body) ModPage(ModInfo mod, UIElement enableSwitch)
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Header band
        var headerBand = new Border
        {
            Background = new SolidColorBrush(mod.Color),
            CornerRadius = new CornerRadius(18, 18, 0, 0),
            Padding = new Thickness(26, 20, 26, 20),

            BorderThickness = new Thickness(0, 0, 0, mod.Color == Colors.White ? 1 : 0)
        };

        var bandGrid = new Grid();
        bandGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // icon tile
        bandGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // text
        bandGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // switch

        // Icon tile: 52 × 52, radius 16, black background, icon 30 in mod colour
        var iconTile = new Border
        {
            Width = 52,
            Height = 52,
            CornerRadius = new CornerRadius(16),
            Background = Brushes.Black,
            Margin = new Thickness(0, 0, 16, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var iconPath = new Path
        {
            Data = mod.Icon,
            Fill = new SolidColorBrush(mod.Color),
            Width = 30,
            Height = 30,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        iconTile.Child = iconPath;
        Grid.SetColumn(iconTile, 0);
        bandGrid.Children.Add(iconTile);

        // Titles
        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleTb = new TextBlock
        {
            Text = mod.Name,
            FontSize = 24,
            FontWeight = FontWeights.Bold,
            FontFamily = GeistFont,
            Foreground = Brushes.Black
        };
        var descTb = new TextBlock
        {
            Text = mod.Description,
            FontSize = 13,
            FontWeight = FontWeights.Medium,
            FontFamily = GeistFont,
            Foreground = Brushes.Black,
            Margin = new Thickness(0, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };
        textStack.Children.Add(titleTb);
        textStack.Children.Add(descTb);
        Grid.SetColumn(textStack, 1);
        bandGrid.Children.Add(textStack);

        // Switch
        enableSwitch.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        if (enableSwitch is CheckBox cb)
        {
            cb.SetResourceReference(CheckBox.StyleProperty, "PsSwitchOnColor");
            var brush = new SolidColorBrush(mod.Color);
            brush.Freeze();
            cb.Tag = brush;
        }
        Grid.SetColumn(enableSwitch, 2);
        bandGrid.Children.Add(enableSwitch);

        headerBand.Child = bandGrid;
        Grid.SetRow(headerBand, 0);
        root.Children.Add(headerBand);

        // Body stack panel
        var body = new StackPanel
        {
            Margin = new Thickness(26, 18, 26, 24)
        };
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        return (root, body);
    }

    public static StackPanel Section(string header, params UIElement[] content) => Section(header, (string?)null, content);

    public static StackPanel Section(string header, string? rightNote, params UIElement[] content)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };

        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var headerTb = CreateTextBlock(header.ToUpperInvariant(), 12, FontWeights.SemiBold, "Ps.TextSecondary");
        Grid.SetColumn(headerTb, 0);
        headerGrid.Children.Add(headerTb);

        if (!string.IsNullOrEmpty(rightNote))
        {
            var noteTb = CreateTextBlock(rightNote, 12, FontWeights.Medium, "Ps.TextSecondary");
            Grid.SetColumn(noteTb, 1);
            headerGrid.Children.Add(noteTb);
        }

        stack.Children.Add(headerGrid);

        foreach (var c in content)
        {
            stack.Children.Add(c);
        }

        return stack;
    }

    public static Border Card(params UIElement[] rows)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 8)
        };
        card.SetResourceReference(Border.BackgroundProperty, "Ps.Card");
        card.SetResourceReference(Border.BorderBrushProperty, "Ps.CardBorder");

        var stack = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0)
            {
                var divider = new Border { Height = 1 };
                divider.SetResourceReference(Border.BackgroundProperty, "Ps.Divider");
                stack.Children.Add(divider);
            }
            stack.Children.Add(rows[i]);
        }
        card.Child = stack;
        return card;
    }

        public static Border Row(string title, string? description, params UIElement[] trailing) =>
        Row(null, title, description, trailing);

    public static Border Row(string title, TextBlock description, params UIElement[] trailing) =>
        Row(null, title, description, trailing);

    public static Border RowWithDesc(string title, TextBlock description, params UIElement[] trailing) =>
        Row(null, title, description, trailing);

    public static Border RowWithDesc(UIElement? leading, string title, TextBlock descTb, params UIElement[] trailing) =>
        Row(leading, title, descTb, trailing);

    public static Border Row(UIElement? leading, string title, TextBlock descTb, params UIElement[] trailing)
    {
        var border = new Border
        {
            Padding = new Thickness(16, 10, 16, 10),
            MinHeight = 52
        };

        var grid = new Grid();

        int colIdx = 0;
        if (leading != null)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            leading.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 14, 0));
            leading.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            Grid.SetColumn(leading, colIdx++);
            grid.Children.Add(leading);
        }

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleTb = CreateTextBlock(title, 14, FontWeights.SemiBold, "Ps.Text");
        textStack.Children.Add(titleTb);

        descTb.Margin = new Thickness(0, 2, 0, 0);
        descTb.TextWrapping = TextWrapping.Wrap;
        textStack.Children.Add(descTb);
        Grid.SetColumn(textStack, colIdx++);
        grid.Children.Add(textStack);

        for (int i = 0; i < trailing.Length; i++)
        {
            var t = trailing[i];
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            t.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            if (i > 0) t.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 0, 0));
            Grid.SetColumn(t, colIdx++);
            grid.Children.Add(t);
        }

        border.Child = grid;
        return border;
    }

    public static Border Row(UIElement? leading, string title, string? description, params UIElement[] trailing)
    {
        var border = new Border
        {
            Padding = new Thickness(16, 10, 16, 10),
            MinHeight = 52
        };

        var grid = new Grid();

        int colIdx = 0;
        if (leading != null)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            leading.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 14, 0));
            leading.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            Grid.SetColumn(leading, colIdx++);
            grid.Children.Add(leading);
        }

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleTb = CreateTextBlock(title, 14, FontWeights.SemiBold, "Ps.Text");
        textStack.Children.Add(titleTb);

        if (!string.IsNullOrEmpty(description))
        {
            var descTb = CreateTextBlock(description, 12, FontWeights.Medium, "Ps.TextSecondary");
            descTb.Margin = new Thickness(0, 2, 0, 0);
            descTb.TextWrapping = TextWrapping.Wrap;
            textStack.Children.Add(descTb);
        }
        Grid.SetColumn(textStack, colIdx++);
        grid.Children.Add(textStack);

        for (int i = 0; i < trailing.Length; i++)
        {
            var t = trailing[i];
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            t.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            if (i > 0) t.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 0, 0));
            Grid.SetColumn(t, colIdx++);
            grid.Children.Add(t);
        }

        border.Child = grid;
        if (!string.IsNullOrEmpty(description))
        {
            AutomationProperties.SetHelpText(border, description);
        }

        return border;
    }

    public static CheckBox Switch(bool on, Action<bool> changed, string automationName)
    {
        var cb = new ClickableSwitch { IsChecked = on };
        cb.SetResourceReference(CheckBox.StyleProperty, "PsSwitch");
        AutomationProperties.SetName(cb, automationName);
        cb.Click += (_, _) => changed(cb.IsChecked == true);
        return cb;
    }

    public static Border Segmented<T>((T Value, string Label)[] options, T selected, Action<T> changed, string automationName)
    {
        var track = new Border
        {
            CornerRadius = new CornerRadius(17),
            Padding = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        track.SetResourceReference(Border.BackgroundProperty, "Ps.SegmentTrack");

        var stack = new StackPanel
        {
            Orientation = Orientation.Horizontal
        };
        KeyboardNavigation.SetDirectionalNavigation(stack, KeyboardNavigationMode.Cycle);

        string groupName = Guid.NewGuid().ToString("N");

        foreach (var opt in options)
        {
            var rb = new ClickableChoice
            {
                Content = opt.Label,
                GroupName = groupName,
                Tag = opt.Value,
                IsChecked = EqualityComparer<T>.Default.Equals(opt.Value, selected)
            };
            rb.SetResourceReference(FrameworkElement.StyleProperty, "PsSegmentItem");
            AutomationProperties.SetName(rb, $"{automationName}: {opt.Label}");
            rb.Click += (_, _) =>
            {
                if (rb.IsChecked == true) changed(opt.Value);
            };
            stack.Children.Add(rb);
        }

        track.Child = stack;
        AutomationProperties.SetName(track, automationName);
        return track;
    }

    public static ComboBox Select<T>((T Value, string Label)[] options, T selected, Action<T> changed, string automationName)
    {
        var combo = new ComboBox();
        combo.SetResourceReference(ComboBox.StyleProperty, "PsSelect");
        AutomationProperties.SetName(combo, automationName);

        int selectedIdx = -1;
        for (int i = 0; i < options.Length; i++)
        {
            var opt = options[i];
            combo.Items.Add(new ComboBoxItem { Content = opt.Label, Tag = opt.Value });
            if (EqualityComparer<T>.Default.Equals(opt.Value, selected))
            {
                selectedIdx = i;
            }
        }

        if (selectedIdx >= 0) combo.SelectedIndex = selectedIdx;

        bool initialized = false;
        combo.Loaded += (_, _) => initialized = true;
        combo.SelectionChanged += (_, _) =>
        {
            if (initialized && combo.SelectedItem is ComboBoxItem item && item.Tag is T val)
            {
                changed(val);
            }
        };

        return combo;
    }

    public static System.Windows.Controls.Button Button(string text, Action click, string? automationName = null, Geometry? icon = null)
    {
        var btn = new System.Windows.Controls.Button();
        btn.SetResourceReference(FrameworkElement.StyleProperty, "PsButton");
        if (automationName != null) AutomationProperties.SetName(btn, automationName);

        if (icon != null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var path = new Path
            {
                Data = icon,
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var buttonForeground = new System.Windows.Data.Binding(nameof(Control.Foreground))
            {
                RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(System.Windows.Controls.Button), 1)
            };
            path.SetBinding(Path.FillProperty, buttonForeground);
            sp.Children.Add(path);

            var tb = new TextBlock { Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold, FontFamily = GeistFont, VerticalAlignment = VerticalAlignment.Center };
            tb.SetBinding(TextBlock.ForegroundProperty, buttonForeground);
            sp.Children.Add(tb);
            btn.Content = sp;
        }
        else
        {
            btn.Content = text;
        }

        btn.Click += (_, _) => click();
        return btn;
    }

    public static System.Windows.Controls.Button ButtonPrimary(string text, Action click, string? automationName = null, Geometry? icon = null)
    {
        var btn = Button(text, click, automationName, icon);
        btn.SetResourceReference(FrameworkElement.StyleProperty, "PsButtonPrimary");
        return btn;
    }

    public static System.Windows.Controls.Button ButtonDanger(string text, Action click, string? automationName = null)
    {
        var btn = Button(text, click, automationName, null);
        btn.SetResourceReference(FrameworkElement.StyleProperty, "PsButtonDanger");
        return btn;
    }

    public static System.Windows.Controls.Button IconButton(Geometry icon, string automationName, Action click)
    {
        var btn = new System.Windows.Controls.Button();
        btn.SetResourceReference(FrameworkElement.StyleProperty, "PsIconButton");
        AutomationProperties.SetName(btn, automationName);

        var path = new Path
        {
            Data = icon,
            Width = 20,
            Height = 20,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        path.SetResourceReference(Path.FillProperty, "Ps.Text");
        btn.Content = path;
        btn.Click += (_, _) => click();
        return btn;
    }

    public static Border ModChip(Color color, Geometry icon, double size = 30)
    {
        var border = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 3.0),
            Background = new SolidColorBrush(color),

            BorderThickness = new Thickness(color == Colors.White ? 1 : 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        border.SetResourceReference(Border.BorderBrushProperty, "Ps.CardBorder");

        var path = new Path
        {
            Data = icon,
            Fill = Brushes.Black,
            Width = size * 0.6,
            Height = size * 0.6,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        border.Child = path;
        return border;
    }

    public static UIElement Soon(UIElement row)
    {
        row.IsEnabled = false;
        row.Opacity = 0.45;

        ToolTipService.SetShowOnDisabled(row, true);
        row.SetValue(FrameworkElement.ToolTipProperty, "Coming in a later version");

        string currentName = AutomationProperties.GetName(row);
        if (string.IsNullOrEmpty(currentName)) currentName = "Option";
        AutomationProperties.SetName(row, currentName + " Coming in a later version.");

        // If it's a Border/Grid row, find title TextBlock and append Soon tag
        AddSoonTag(row as Grid ?? (row as Border)?.Child as Grid);
        return row;
    }

    // A mod page whose mod isn't available yet: greys the header switch and tags the title "Soon".
    public static void SoonHeader(Grid modPageContainer, CheckBox headerSwitch)
    {
        headerSwitch.IsEnabled = false;
        headerSwitch.Opacity = 0.45;
        if (modPageContainer.Children.Count > 0 && modPageContainer.Children[0] is Border headerBand)
            AddSoonTag(headerBand.Child as Grid);
    }

    private static void AddSoonTag(Grid? grid)
    {
        var textStack = grid?.Children.OfType<StackPanel>().FirstOrDefault();
        if (textStack == null || textStack.Children.Count == 0 || textStack.Children[0] is not TextBlock titleTb) return;
        var titlePanel = new StackPanel { Orientation = Orientation.Horizontal };
        textStack.Children.RemoveAt(0);
        titlePanel.Children.Add(titleTb);
        var tagBorder = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6, 2, 6, 2),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        tagBorder.SetResourceReference(Border.BackgroundProperty, "Ps.TagBg");
        tagBorder.Child = CreateTextBlock("Soon", 11, FontWeights.SemiBold, "Ps.TagText");
        titlePanel.Children.Add(tagBorder);
        textStack.Children.Insert(0, titlePanel);
    }

    public static TextBlock Note(string text)
    {
        var tb = CreateTextBlock(text, 12, FontWeights.Medium, "Ps.TextSecondary");
        tb.TextWrapping = TextWrapping.Wrap;
        tb.Margin = new Thickness(0, 0, 0, 8);
        return tb;
    }

    public static UIElement? MiniRow(string miniId)
    {
        var provider = MiniRegistry.Get(miniId);
        if (provider == null) return null;

        var shell = new Border
        {
            Height = 32,
            CornerRadius = new CornerRadius(16),
            Background = Brushes.Black,
            Padding = new Thickness(4, 3, 4, 3),
            VerticalAlignment = VerticalAlignment.Center
        };
        var miniView = new MiniView(provider);
        miniView.Apply(PreviewPresentation(provider));
        miniView.IsHitTestVisible = false;
        shell.Child = miniView;

        bool aodOn = SettingsService.Instance.AodEnabled;
        string desc = aodOn ? provider.MiniDescription : "Turn on the always-on display to see it.";

        var aodSettings = SettingsService.Instance.Aod;
        bool miniOn = aodSettings.IsMiniEnabled(miniId, provider.DefaultEnabled);

        var switchControl = Switch(miniOn, on =>
        {
            SettingsService.Instance.UpdateAod(a => a.Minis[miniId] = on);
        }, $"Show {provider.MiniName} on AOD");

        var label = CreateTextBlock("Show on AOD", 12, FontWeights.Medium, "Ps.TextSecondary");

        return Row(shell, provider.MiniName, desc, label, switchControl);
    }

    // What a mini looks like on the AOD. One with nothing to show right now (its mod is off, nothing is playing)
    // is previewed with its name in its usual colour, rather than as an empty pill.
    public static MiniPresentation PreviewPresentation(IMiniProvider provider)
    {
        var p = provider.MiniPresentation;
        if (p.Visible && !string.IsNullOrEmpty(p.Text)) return p;
        string mod = provider.MiniId.Split('.')[0];
        var surface = p.Surface.A == 0 ? ModColors.Get(mod) : p.Surface;
        var icon = p.Icon == null || p.Icon.IsEmpty() ? SettingsIcons.ForMod(mod) : p.Icon;
        return new MiniPresentation(true, icon, provider.MiniName, surface);
    }

    public static StackPanel PreviewStates(params (string Label, Action Action)[] items)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
        if (!SettingsService.Instance.DeveloperMode) return stack;

        var header = CreateTextBlock("PREVIEW STATES", 12, FontWeights.SemiBold, "Ps.TextSecondary");
        header.Margin = new Thickness(0, 0, 0, 8);
        stack.Children.Add(header);

        var wrap = new WrapPanel();
        foreach (var (lbl, act) in items)
        {
            var btn = Button(lbl, act, $"Preview {lbl}");
            btn.Height = 30;
            btn.Margin = new Thickness(0, 0, 6, 6);
            wrap.Children.Add(btn);
        }
        stack.Children.Add(wrap);
        return stack;
    }

    // A slider with its value as a percentage beside it (e.g. pod opacity, AOD transparency).
    // A slider over named steps (e.g. Flurries … Blizzard) that shows the current step's name beside it.
    public static (StackPanel Panel, Slider Slider, TextBlock Label) StepSlider(string[] names, int value,
        Action<int> changed, string automationName)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider
        {
            Minimum = 0, Maximum = names.Length - 1, SmallChange = 1, LargeChange = 1, TickFrequency = 1,
            IsSnapToTickEnabled = true, Value = Math.Clamp(value, 0, names.Length - 1), VerticalAlignment = VerticalAlignment.Center
        };
        slider.SetResourceReference(FrameworkElement.StyleProperty, "PsSlider");
        AutomationProperties.SetName(slider, automationName);
        var label = CreateTextBlock(names[(int)slider.Value], 13, FontWeights.SemiBold, "Ps.Text");
        label.Width = 64;
        label.TextAlignment = TextAlignment.Right;
        label.Margin = new Thickness(10, 0, 0, 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        bool ready = false;
        slider.ValueChanged += (_, e) =>
        {
            int step = Math.Clamp((int)Math.Round(e.NewValue), 0, names.Length - 1);
            label.Text = names[step];
            AutomationProperties.SetItemStatus(slider, names[step]);
            if (ready) changed(step);
        };
        ready = true;
        panel.Children.Add(slider);
        panel.Children.Add(label);
        return (panel, slider, label);
    }

    public static (StackPanel Panel, Slider Slider, TextBlock Label) PercentSlider(int min, int max, int step, int value,
        Action<int> changed, string automationName)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider
        {
            Minimum = min, Maximum = max, SmallChange = step, LargeChange = step, TickFrequency = step,
            IsSnapToTickEnabled = true, Value = value, VerticalAlignment = VerticalAlignment.Center
        };
        slider.SetResourceReference(FrameworkElement.StyleProperty, "PsSlider");
        AutomationProperties.SetName(slider, automationName);
        var label = CreateTextBlock($"{value}%", 13, FontWeights.SemiBold, "Ps.Text");
        label.Width = 40;
        label.TextAlignment = TextAlignment.Right;
        label.Margin = new Thickness(10, 0, 0, 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        bool ready = false;
        slider.ValueChanged += (_, e) =>
        {
            int pct = (int)Math.Round(e.NewValue);
            label.Text = $"{pct}%";
            if (ready) changed(pct);
        };
        ready = true;
        panel.Children.Add(slider);
        panel.Children.Add(label);
        return (panel, slider, label);
    }

    public static void UpdateSegmented<T>(Border segmentedBorder, T selectedValue)
    {
        if (segmentedBorder.Child is StackPanel stack)
        {
            foreach (var child in stack.Children.OfType<RadioButton>())
            {
                if (child.Tag is T val)
                {
                    child.IsChecked = EqualityComparer<T>.Default.Equals(val, selectedValue);
                }
            }
        }
    }

    public static void UpdateSelect<T>(ComboBox combo, T selectedValue)
    {
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item && item.Tag is T val && EqualityComparer<T>.Default.Equals(val, selectedValue))
            {
                combo.SelectedIndex = i;
                break;
            }
        }
    }
}
