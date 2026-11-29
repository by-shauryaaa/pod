using System;
using System.Windows.Controls;
using AgyPet.Config;

namespace AgyPet.Views.PodSettings.Pages;

// Settings → Edge light: a soft light around the screen's edges that lights your face on video calls
// (docs/edge-light-plan.md).
public sealed class EdgeLightPage : SettingsPage
{
    public override string Id => "edgelight";

    // Changing how the light looks shows it for a moment, so you can see what you picked.
    private static readonly TimeSpan TweakPreview = TimeSpan.FromSeconds(4);

    private readonly StackPanel _mainStack;
    private Border _modeSegmented = null!;
    private Slider _brightnessSlider = null!;
    private Slider _warmthSlider = null!;
    private Slider _widthSlider = null!;
    private CheckBox _dodgeSwitch = null!;
    private TextBlock _statusNote = null!;
    private bool _loading;

    public EdgeLightPage()
    {
        _mainStack = SettingsUi.Page("Edge light", "A soft light around the screen that lights your face on video calls.");
        Content = _mainStack;
        BuildLightSection();
        RefreshStatus();
    }

    private void Tweak(Action<EdgeLightSettings> change)
    {
        if (_loading) return;
        SettingsService.Instance.UpdateEdgeLight(change);
        MainWindow.Instance?.PreviewEdgeLight(TweakPreview);
    }

    private void BuildLightSection()
    {
        var s = SettingsService.Instance.EdgeLight;

        _modeSegmented = SettingsUi.Segmented(new[]
        {
            (EdgeLightMode.Off, "Off"),
            (EdgeLightMode.WithCamera, "With the camera"),
            (EdgeLightMode.Always, "Always")
        }, s.Mode, v => { if (!_loading) SettingsService.Instance.UpdateEdgeLight(c => c.Mode = v); }, "Edge light");

        var (brightnessPanel, brightnessSlider, _) = SettingsUi.StepSlider(EdgeLightSettings.BrightnessNames, s.Brightness,
            v => Tweak(c => c.Brightness = v), "Edge light brightness");
        _brightnessSlider = brightnessSlider;

        var (warmthPanel, warmthSlider, _) = SettingsUi.StepSlider(EdgeLightSettings.WarmthNames, s.Warmth,
            v => Tweak(c => c.Warmth = v), "Edge light warmth");
        _warmthSlider = warmthSlider;

        var (widthPanel, widthSlider, _) = SettingsUi.StepSlider(EdgeLightSettings.WidthNames, s.Width,
            v => Tweak(c => c.Width = v), "Edge light width");
        _widthSlider = widthSlider;

        _dodgeSwitch = SettingsUi.Switch(s.DodgePointer, on =>
        {
            if (!_loading) SettingsService.Instance.UpdateEdgeLight(c => c.DodgePointer = on);
        }, "Edge light moves out of the way");

        var preview = SettingsUi.Button("Preview for 10 seconds", () => MainWindow.Instance?.PreviewEdgeLight(TimeSpan.FromSeconds(10)),
            "Preview the edge light");

        var card = SettingsUi.Card(
            SettingsUi.Row("Turn on", "With the camera lights up while any app is using your camera", _modeSegmented),
            SettingsUi.Row("Brightness", "How strong the light is", brightnessPanel),
            SettingsUi.Row("Warmth", "From candlelight to cool daylight", warmthPanel),
            SettingsUi.Row("Width", "How far the light reaches in from the edges", widthPanel),
            SettingsUi.Row("Move out of the way", "The light fades where your pointer gets near it", _dodgeSwitch),
            SettingsUi.Row("Preview", "Shows the light for a few seconds, whatever it's set to", preview));

        _statusNote = SettingsUi.Note("");
        var section = SettingsUi.Section("EDGE LIGHT", card, _statusNote);
        section.Tag = "edgelight";
        _mainStack.Children.Add(section);
    }

    private void RefreshStatus()
    {
        string when = SettingsService.Instance.EdgeLight.Mode switch
        {
            EdgeLightMode.WithCamera => "The light comes on while an app uses your camera and goes off a few seconds after it stops.",
            EdgeLightMode.Always => "The light stays on.",
            _ => "The light is off. You can still turn it on from the tray menu."
        };
        _statusNote.Text = when + " It lights the display the pod is on, and you can click through it.";
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is not (nameof(SettingsService.EdgeLight) or null or "")) return;
        var s = SettingsService.Instance.EdgeLight;
        _loading = true;
        try
        {
            SettingsUi.UpdateSegmented(_modeSegmented, s.Mode);
            if ((int)Math.Round(_brightnessSlider.Value) != s.Brightness) _brightnessSlider.Value = s.Brightness;
            if ((int)Math.Round(_warmthSlider.Value) != s.Warmth) _warmthSlider.Value = s.Warmth;
            if ((int)Math.Round(_widthSlider.Value) != s.Width) _widthSlider.Value = s.Width;
            if (_dodgeSwitch.IsChecked != s.DodgePointer) _dodgeSwitch.IsChecked = s.DodgePointer;
        }
        finally { _loading = false; }
        RefreshStatus();
    }
}
