using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AgyPet.Controls;

// The 2-second Scrobbler flash (plan §4): "Scrobbled" over the song title, no icon, no logo.
public sealed class ScrobbleFlashView : Grid
{
    private readonly TextBlock _subtitle = Text("PodSubtitleStyle", 13, "Scrobbled"), _title = Text("PodTitleStyle", 16);
    public string Title => _title.Text;

    public ScrobbleFlashView()
    {
        var stack = new StackPanel { Margin = PodVisualSpec.CollapsedPadding, VerticalAlignment = VerticalAlignment.Center };
        _subtitle.Margin = new Thickness(0, 0, 0, 1);
        stack.Children.Add(_subtitle);
        stack.Children.Add(_title);
        Children.Add(stack);
    }

    private static TextBlock Text(string style, double height, string text = "")
    {
        var value = new TextBlock { Text = text, Height = height, TextTrimming = TextTrimming.CharacterEllipsis };
        value.SetResourceReference(StyleProperty, style);
        return value;
    }

    public void Apply(string title, string artist)
    {
        _title.Text = title;
        AutomationProperties.SetName(this, artist.Length > 0 ? $"Scrobbled {title} by {artist}" : $"Scrobbled {title}");
    }
}
