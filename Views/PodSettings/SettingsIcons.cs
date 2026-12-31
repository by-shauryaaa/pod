using System.Windows.Media;
using AgyPet.Controls;

namespace AgyPet.Views.PodSettings;

public static class SettingsIcons
{
    public static Geometry Overview => MaterialSymbols.SpaceDashboard;
    public static Geometry Aod => MaterialSymbols.ViewCompact;
    public static Geometry PodTray => MaterialSymbols.Tune;
    public static Geometry EdgeLight => MaterialSymbols.EdgeLight;
    public static Geometry Festive => MaterialSymbols.AcUnit;
    public static Geometry Calendar => MaterialSymbols.EventNote;
    public static Geometry Music => MaterialSymbols.MusicNote;
    public static Geometry Pomodoro => MaterialSymbols.Nutrition;
    public static Geometry Screenshots => MaterialSymbols.ScreenshotFrame2;
    public static Geometry Downloads => MaterialSymbols.DownloadRounded;
    public static Geometry Dictation => WaveLips.Still;
    public static Geometry SystemMod => MaterialSymbols.Computer;
    public static Geometry Wifi => MaterialSymbols.WifiRounded;
    public static Geometry Weather => MaterialSymbols.PartlyCloudyDay;
    public static Geometry Antigravity => MaterialSymbols.Antigravity;
    public static Geometry Privacy => MaterialSymbols.Shield;
    public static Geometry About => MaterialSymbols.Info;
    public static Geometry Info => MaterialSymbols.Info;
    public static Geometry Close => MaterialSymbols.Close;
    public static Geometry Search => MaterialSymbols.Search;
    public static Geometry DragHandle => MaterialSymbols.DragIndicator;
    public static Geometry ExpandMore => MaterialSymbols.ExpandMore;
    public static Geometry ExpandLess => MaterialSymbols.ExpandLess;
    public static Geometry StatusOk => MaterialSymbols.CheckCircle;
    public static Geometry StatusProblem => MaterialSymbols.Error;
    public static Geometry OpenInNew => MaterialSymbols.OpenInNew;
    public static Geometry Refresh => MaterialSymbols.Refresh;
    public static Geometry RestartAlt => MaterialSymbols.RestartAlt;
    public static Geometry Settings => MaterialSymbols.Settings;
    public static Geometry PowerSettingsNew => MaterialSymbols.PowerSettingsNew;
    public static Geometry Apps => MaterialSymbols.Apps;
    public static Geometry Folder => MaterialSymbols.Folder;
    public static Geometry Files => MaterialSymbols.Folder;
    public static Geometry Tune => MaterialSymbols.Tune;
    public static Geometry Shield => MaterialSymbols.Shield;
    public static Geometry PauseCircle => MaterialSymbols.PauseCircle;
    public static Geometry PlayCircle => MaterialSymbols.PlayCircle;

    // A mod's icon by id; also the built-in minis ("datetime", "battery").
    public static Geometry ForMod(string? modId) => modId?.ToLowerInvariant() switch
    {
        "calendar" => Calendar,
        "music" => Music,
        "pomodoro" => Pomodoro,
        "screenshots" => Screenshots,
        "downloads" => Downloads,
        "files" => Files,
        "dictation" => Dictation,
        "system" => SystemMod,
        "captiveportal" or "wifi" => Wifi,
        "apps" => MaterialSymbols.Mic,
        "weather" => Weather,
        "antigravity" => Antigravity,
        "battery" => MaterialSymbols.BatteryFull,
        _ => MaterialSymbols.Schedule
    };
}
