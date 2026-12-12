using System;
using System.Windows;
using System.Windows.Controls;
using AgyPet.Config;

namespace AgyPet.Views.PodSettings.Pages;

// Settings → Festive: snow (docs/snow-plan.md) and Ultra Festive (docs/ultra-festive-plan.md).
public sealed class FestivePage : SettingsPage
{
    public override string Id => "festive";

    private readonly StackPanel _mainStack;
    private Border _scheduleSegmented = null!;
    private Slider _intensitySlider = null!;
    private Slider _speedSlider = null!;
    private Border _coverageSegmented = null!;
    private CheckBox _settleSwitch = null!;
    private CheckBox _taskbarSwitch = null!;
    private CheckBox _frostSwitch = null!;
    private CheckBox _batterySwitch = null!;
    private TextBlock _statusNote = null!;
    private Border _ultraSegmented = null!;
    private CheckBox _lightsSwitch = null!, _snowmanSwitch = null!, _santaSwitch = null!, _songsSwitch = null!, _cinemaSwitch = null!;
    private TextBlock _ultraNote = null!;
    private bool _loading;

    public FestivePage()
    {
        _mainStack = SettingsUi.Page("Festive", "Seasonal touches for the pod.");
        Content = _mainStack;
        BuildSnowSection();
        BuildUltraSection();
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

        _taskbarSwitch = SettingsUi.Switch(s.SettleOnTaskbar, on =>
        {
            if (!_loading) SettingsService.Instance.UpdateSnow(c => c.SettleOnTaskbar = on);
        }, "Snow settles on the taskbar");

        _frostSwitch = SettingsUi.Switch(s.FrostPod, on =>
        {
            if (!_loading) SettingsService.Instance.UpdateSnow(c => c.FrostPod = on);
        }, "Frost and icicles on the pod");

        _batterySwitch = SettingsUi.Switch(s.OnBattery, on =>
        {
            if (!_loading) SettingsService.Instance.UpdateSnow(c => c.OnBattery = on);
        }, "Snow on battery");

        var preview = SettingsUi.Button("Preview for a minute", () => MainWindow.Instance?.PreviewSnow(TimeSpan.FromMinutes(1)),
            "Preview snow for a minute");

        var card = SettingsUi.Card(
            SettingsUi.Row("Let it snow", "In December means 1 December to 6 January", _scheduleSegmented),
            SettingsUi.Row("Intensity", "How much snow falls, and how quickly it piles up", intensityPanel),
            SettingsUi.Row("Fall speed", "How fast the flakes drift down", speedPanel),
            SettingsUi.Row("Where it falls", "Across the screen, or only near the pod", _coverageSegmented),
            SettingsUi.Row("Settle on the pod", "Snow piles up on the pod and slides off the ends", _settleSwitch),
            SettingsUi.Row("Settle on the taskbar", "Snow drifts along the taskbar and slowly melts", _taskbarSwitch),
            SettingsUi.Row("Frost and icicles", "The pod frosts over the longer it's up. During a Pomodoro, the frost is the timer", _frostSwitch),
            SettingsUi.Row("Snow on battery", "Keep snowing on battery power or Energy Saver", _batterySwitch),
            SettingsUi.Row("Preview", "Snow falls for a minute, even outside December or when the pod is idle", preview));

        _statusNote = SettingsUi.Note("");
        var section = SettingsUi.Section("SNOW", card, _statusNote);
        section.Tag = "snow";
        _mainStack.Children.Add(section);
    }

    private void BuildUltraSection()
    {
        var f = SettingsService.Instance.Festive;
        _ultraSegmented = SettingsUi.Segmented(new[]
        {
            (FestiveSchedule.Off, "Off"),
            (FestiveSchedule.ChristmasWeek, "22–31 December"),
            (FestiveSchedule.Always, "Always")
        }, f.Schedule, v => { if (!_loading) SettingsService.Instance.UpdateFestive(c => c.Schedule = v); }, "Ultra Festive");

        CheckBox Toggle(bool on, Action<FestiveSettings, bool> set, string name) =>
            SettingsUi.Switch(on, v => { if (!_loading) SettingsService.Instance.UpdateFestive(c => set(c, v)); }, name);
        _lightsSwitch = Toggle(f.Lights, (c, v) => c.Lights = v, "Christmas lights");
        _snowmanSwitch = Toggle(f.Snowman, (c, v) => c.Snowman = v, "Snowman");
        _santaSwitch = Toggle(f.Santa, (c, v) => c.Santa = v, "Santa");
        _songsSwitch = Toggle(f.LightsForSongs, (c, v) => c.LightsForSongs = v, "Lights for Christmas songs");
        _cinemaSwitch = Toggle(f.CinemaThemes, (c, v) => c.CinemaThemes = v, "Dune and Doomsday modes");

        var all = SettingsUi.Button("For a minute", () => MainWindow.Instance?.PreviewFestive(TimeSpan.FromMinutes(1)), "Preview Ultra Festive for a minute");
        var santa = SettingsUi.Button("Santa", () => MainWindow.Instance?.PreviewSanta(), "Preview Santa");
        var newYear = SettingsUi.Button("New Year", () => MainWindow.Instance?.PreviewNewYear(), "Preview New Year");
        var dune = SettingsUi.Button("Dune", () => MainWindow.Instance?.PreviewDune(TimeSpan.FromMinutes(1)), "Preview Dune spice storm");
        var doomsday = SettingsUi.Button("Doomsday", () => MainWindow.Instance?.PreviewDoomsday(TimeSpan.FromMinutes(1)), "Preview Doomsday aurora and runes");
        santa.Margin = newYear.Margin = dune.Margin = doomsday.Margin = new Thickness(6, 0, 0, 0);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(all); buttons.Children.Add(santa); buttons.Children.Add(newYear);
        buttons.Children.Add(dune); buttons.Children.Add(doomsday);

        _ultraNote = SettingsUi.Note("");
        var section = SettingsUi.Section("ULTRA FESTIVE", SettingsUi.Card(
            SettingsUi.Row("Ultra Festive", "The whole screen joins in", _ultraSegmented),
            SettingsUi.Row("Christmas lights", "Along the top of the screen. Point at the dodgy bulb to fix it", _lightsSwitch),
            SettingsUi.Row("Snowman", "Builds himself on the taskbar. Mind your pointer", _snowmanSwitch),
            SettingsUi.Row("Santa", "Flies past when a long Antigravity task finishes, and hourly on Christmas Eve", _santaSwitch),
            SettingsUi.Row("Lights for Christmas songs", "Any day of the year, until the song ends. Needs the Music mod", _songsSwitch),
            SettingsUi.Row("Dune & Doomsday", "Triggers on matching music, all day 17 December (Doomsday), and rare cameos until New Year", _cinemaSwitch),
            SettingsUi.Row("Preview", "Festive, a fly-past, countdown, or movie themes", buttons)), _ultraNote);
        section.Tag = "ultra";
        _mainStack.Children.Add(section);
    }

    private void RefreshUltraNote()
    {
        var f = SettingsService.Instance.Festive;
        string when = f.Schedule switch
        {
            FestiveSchedule.Off => f.LightsForSongs ? "Only the lights, for Christmas songs." : "Ultra Festive is off.",
            FestiveSchedule.Always => "Ultra Festive is on.",
            _ => f.IsOnAt(DateTime.Now) ? "Ultra Festive is on until New Year." : "Ultra Festive starts on 22 December."
        };
        _ultraNote.Text = when + " It hides during full-screen apps and games.";
    }

    private void RefreshStatus()
    {
        RefreshUltraNote();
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
        if (propertyName is not (nameof(SettingsService.Snow) or nameof(SettingsService.Festive) or null or "")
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
            if (_taskbarSwitch.IsChecked != s.SettleOnTaskbar) _taskbarSwitch.IsChecked = s.SettleOnTaskbar;
            if (_frostSwitch.IsChecked != s.FrostPod) _frostSwitch.IsChecked = s.FrostPod;
            if (_batterySwitch.IsChecked != s.OnBattery) _batterySwitch.IsChecked = s.OnBattery;
            var f = SettingsService.Instance.Festive;
            SettingsUi.UpdateSegmented(_ultraSegmented, f.Schedule);
            if (_lightsSwitch.IsChecked != f.Lights) _lightsSwitch.IsChecked = f.Lights;
            if (_snowmanSwitch.IsChecked != f.Snowman) _snowmanSwitch.IsChecked = f.Snowman;
            if (_santaSwitch.IsChecked != f.Santa) _santaSwitch.IsChecked = f.Santa;
            if (_songsSwitch.IsChecked != f.LightsForSongs) _songsSwitch.IsChecked = f.LightsForSongs;
            if (_cinemaSwitch.IsChecked != f.CinemaThemes) _cinemaSwitch.IsChecked = f.CinemaThemes;
        }
        finally { _loading = false; }
        RefreshStatus();
    }
}
