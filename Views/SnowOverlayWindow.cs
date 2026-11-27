using AgyPet.Controls.Snow;

namespace AgyPet.Views;

// A click-through window over the pod display's work area that shows the snow (docs/snow-plan.md).
// It sits directly below the pod in z-order, so the pod draws over the snow and flakes pass behind it.
public sealed class SnowOverlayWindow : ClickThroughOverlayWindow
{
    public SnowLayer Layer { get; } = new();

    public SnowOverlayWindow()
    {
        Title = "agPod snow";
        Content = Layer;
    }
}
