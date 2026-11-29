using System;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;

namespace AgyPet.Modules.Minis;

// Built-in Edge light mini: click it to turn the edge light on or off (docs/edge-light-plan.md).
// Grey while the light is off; lit in the light's own colour while it's on.
public sealed class EdgeLightMini : IMiniProvider
{
    public const string Id = "edgelight";
    public static readonly Color OffSurface = Color.FromRgb(0x9A, 0x9A, 0x9A);

    private readonly Action _toggle;
    private bool _on;

    public EdgeLightMini(Action? toggle = null)
    {
        _toggle = toggle ?? (() => MainWindow.Instance?.ToggleEdgeLight());
        SettingsService.Instance.PropertyChanged += (_, e) =>
        {
            // Warmth changes the lit colour.
            if (_on && e.PropertyName == nameof(SettingsService.EdgeLight)) MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public string MiniId => Id;
    public string MiniName => "Edge light";
    public string MiniDescription => "Turn the edge light on or off";
    public Geometry MiniIcon => MaterialSymbols.EdgeLight;
    public bool DefaultEnabled => false;

    public bool IsLightOn => _on;

    public event EventHandler? MiniPresentationChanged;

    public MiniPresentation MiniPresentation => new(true, MaterialSymbols.EdgeLight, "Edge light",
        _on ? SettingsService.Instance.EdgeLight.Color : OffSurface);

    // The pod tells the mini whenever the light shows or hides, whatever turned it on.
    public void SetLightOn(bool on)
    {
        if (_on == on) return;
        _on = on;
        MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    public void OnMiniClicked() => _toggle();
}
