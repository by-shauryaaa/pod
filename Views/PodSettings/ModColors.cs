using System.Windows.Media;
using AgyPet.Controls;
using AgyPet.Modules.Music;

namespace AgyPet.Views.PodSettings;

public static class ModColors
{
    public static Color Calendar => PodVisualSpec.White;
    public static Color Music => MusicModule.DefaultSurface;
    public static Color Pomodoro => PodVisualSpec.PodOrange;
    public static Color Screenshots => PodVisualSpec.Turquoise;
    public static Color Downloads => PodVisualSpec.Chartreuse;
    public static Color Dictation => PodPalette.Pink;
    public static Color CaptivePortal => PodVisualSpec.Canary;
    public static Color Wifi => CaptivePortal;
    public static Color Weather => PodPalette.Sky;
    public static Color Antigravity => PodPalette.Blue;

    public static Color Get(string? modId) => modId?.ToLowerInvariant() switch
    {
        "calendar" => Calendar,
        "music" => Music,
        "pomodoro" => Pomodoro,
        "screenshots" => Screenshots,
        "downloads" => Downloads,
        "dictation" => Dictation,
        "captiveportal" or "wifi" => CaptivePortal,
        "weather" => Weather,
        "antigravity" => Antigravity,
        _ => Colors.White
    };
}
