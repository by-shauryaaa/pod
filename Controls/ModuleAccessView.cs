using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgyPet.Controls;

// Small reusable access view; the module supplies data and explicit actions.
public sealed class ModuleAccessView : StackPanel
{
    public bool StackActions { get; init; }
    private readonly System.Windows.Shapes.Path _icon = new() { Width = 24, Height = 24, Stretch = Stretch.Uniform, Fill = Brushes.Black };
    private readonly TextBlock _subtitle = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _title = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _detail = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) };
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal };

    public ModuleAccessView()
    {
        Margin = PodVisualSpec.CollapsedPadding;
        var header = new Grid { Height = 30 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.Children.Add(_icon);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _subtitle.SetResourceReference(TextBlock.StyleProperty, "PodSubtitleStyle");
        _title.SetResourceReference(TextBlock.StyleProperty, "PodTitleStyle");
        _title.ToolTip = null;
        _detail.SetResourceReference(TextBlock.StyleProperty, "PodBodyTextStyle");
        text.Children.Add(_subtitle);
        text.Children.Add(_title);
        Grid.SetColumn(text, 2);
        header.Children.Add(text);
        Children.Add(header);
        Children.Add(_detail);
        Children.Add(_actions);
    }

    public void Apply(Geometry icon, string subtitle, string title, string? detail, bool expanded,
        params (string Label, Action Action)[] actions)
    {
        _icon.Data = icon;
        _subtitle.Text = subtitle;
        _title.Text = title;
        _detail.Text = detail ?? "";
        _detail.Visibility = expanded && !string.IsNullOrEmpty(detail) ? Visibility.Visible : Visibility.Collapsed;
        _actions.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        _actions.Orientation = StackActions ? Orientation.Vertical : Orientation.Horizontal;
        // Keep buttons stationary and captured clicks intact while module data refreshes.
        bool rebuild = _actions.Children.Count != actions.Length || _actions.Children.OfType<Button>()
            .Select(b => b.Content?.ToString()).Where((label, i) => label != actions[i].Label).Any();
        if (rebuild) _actions.Children.Clear();
        for (int i = 0; i < actions.Length; i++)
        {
            var action = actions[i];
            if (!rebuild) { ((Button)_actions.Children[i]).Tag = action.Action; continue; }
            var button = new Button { Content = action.Label, Tag = action.Action, Margin = new Thickness(0, 0, StackActions ? 0 : 4, StackActions ? 4 : 0) };
            button.SetResourceReference(StyleProperty, "PodSecondaryButtonStyle");
            button.Click += (_, _) => ((Action)button.Tag)();
            _actions.Children.Add(button);
        }
        Margin = expanded ? PodVisualSpec.ExpandedPadding : PodVisualSpec.CollapsedPadding;
    }
}
