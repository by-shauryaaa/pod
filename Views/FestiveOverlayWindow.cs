using System.Windows;

namespace AgyPet.Views;

// A click-through window for one part of Ultra Festive: the lights, the snowman or the sky (docs/ultra-festive-plan.md).
public sealed class FestiveOverlayWindow : ClickThroughOverlayWindow
{
    public FestiveOverlayWindow(string title, FrameworkElement layer)
    {
        Title = title;
        Content = layer;
    }
}
