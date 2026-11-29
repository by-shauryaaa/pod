using System;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;

namespace AgyPet.Views.PodSettings.Pages;

// Settings → Festive: snow that falls while the pod is active and piles up on it (docs/snow-plan.md).
public sealed class FestivePage : SettingsPage
{
    public override string Id => "festive";

    private readonly StackPanel _mainStack;
    private Border _scheduleSegmented = null!;
    private Slider _intensitySlider = null!;
    private Slider _speedSlider = null!;
    private Border _coverageSegmented = null!;
    private CheckBox _settleSwitch = null!;
    private TextBlock _statusNote = null!;
    private bool _loading;

    public FestivePage()
    {
        _mainStack = SettingsUi.Page("Festive", "Seasonal touches for the pod.");
        Content = _mainStack;
        BuildSnowSection();
        RefreshStatus();
    }

    private void BuildSnowSection()
    {
        var s = SettingsService.Instance.Snow;

        _scheduleSegmented = SettingsUi.Segmented(new[]
        {
            (SnowSchedule.Off, "Off"),
            (SnowSchedule.December, "In December"),
            (SnowSchedule.Always, "Always")
        }, s.Schedule, v => { if (!_loading) SettingsService.Instance.UpdateSnow(c => c.Schedule = v); }, "Let it snow");

        var (intensityPanel, intensitySlider, _) = SettingsUi.StepSlider(SnowSettings.IntensityNames, s.Intensity,
            v => SettingsService.Instance.UpdateSnow(c => c.Intensity = v), "Snow intensity");
        _intensitySlider = intensitySlider;

        var (speedPanel, speedSlider, _) = SettingsUi.StepSlider(SnowSettings.SpeedNames, s.Speed,
            v => SettingsService.Instance.UpdateSnow(c => c.Speed = v), "Snow fall speed");
        _speedSlider = speedSlider;

        _coverageSegmented = SettingsUi.Segmented(new[]
        {
            (SnowCoverage.WholeScreen, "Whole screen"),
            (SnowCoverage.AroundPod, "Around the pod")
        }, s.Coverage, v => { if (!_loading) SettingsService.Instance.UpdateSnow(c => c.Coverage = v); }, "Where snow falls");

        _settleSwitch = SettingsUi.Switch(s.SettleOnPod, on =>
        {
            if (!_loading) SettingsService.Instance.UpdateSnow(c => c.SettleOnPod = on);
        }, "Snow settles on the pod");

        var preview = SettingsUi.Button("Preview for a minute", () => MainWindow.Instance?.PreviewSnow(TimeSpan.FromMinutes(1)),
            "Preview snow for a minute");

        var card = SettingsUi.Card(
            SettingsUi.Row("Let it snow", "In December means 1 December to 6 January", _scheduleSegmented),
            SettingsUi.Row("Intensity", "How much snow falls, and how quickly it piles up", intensityPanel),
            SettingsUi.Row("Fall speed", "How fast the flakes drift down", speedPanel),
            SettingsUi.Row("Where it falls", "Across the screen, or only near the pod", _coverageSegmented),
            SettingsUi.Row("Settle on the pod", "Snow piles up on the pod and slides off the ends", _settleSwitch),
            SettingsUi.Row("Preview", "Snow falls for a minute, even outside December or when the pod is idle", preview));

        _statusNote = SettingsUi.Note("");
        var section = SettingsUi.Section("SNOW", card, _statusNote);
        section.Tag = "snow";
        _mainStack.Children.Add(section);
    }

    private void RefreshStatus()
    {
        var s = SettingsService.Instance.Snow;
        string when = s.Schedule switch
        {
            SnowSchedule.Off => "Snow is off.",
            SnowSchedule.Always => "Snow falls whenever the pod is active.",
            _ => SnowSettings.IsSeason(DateTime.Now)
                ? "It's the season: snow falls whenever the pod is active."
                : "Snow starts on 1 December."
        };
        string motion = SettingsService.Instance.CurrentConfig.AnimationMode == AnimationMode.Off
            ? " Animations are set to Off in Pod & tray, so snow won't show."
            : "";
        _statusNote.Text = when + motion + " It stops during full-screen apps and games.";
    }

    public override void OnSettingsChanged(string? propertyName)
    {
        if (propertyName is not (nameof(SettingsService.Snow) or null or "")
            && propertyName != nameof(SettingsService.CurrentConfig)) return;
        var s = SettingsService.Instance.Snow;
        _loading = true;
        try
        {
            SettingsUi.UpdateSegmented(_scheduleSegmented, s.Schedule);
            SettingsUi.UpdateSegmented(_coverageSegmented, s.Coverage);
            if ((int)Math.Round(_intensitySlider.Value) != s.Intensity) _intensitySlider.Value = s.Intensity;
            if ((int)Math.Round(_speedSlider.Value) != s.Speed) _speedSlider.Value = s.Speed;
            if (_settleSwitch.IsChecked != s.SettleOnPod) _settleSwitch.IsChecked = s.SettleOnPod;
        }
        finally { _loading = false; }
        RefreshStatus();
    }
}
