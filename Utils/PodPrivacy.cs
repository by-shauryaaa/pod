using AgyPet.Config;

namespace AgyPet.Utils;

// Privacy mode (for screen sharing). Settings → Privacy & data chooses what it hides, area by area.
public static class PodPrivacy
{
    public const string Calendar = "calendar", Downloads = "downloads", Screenshots = "screenshots",
        Music = "music", Wifi = "wifi", Antigravity = "antigravity", Dictation = "dictation", Apps = "apps";

    // Areas in Settings order, with what they hide when the user hasn't chosen.
    public static readonly (string Area, string Label, bool Default)[] Areas =
    {
        (Calendar, "Calendar event titles", true),
        (Downloads, "Download file names", true),
        (Screenshots, "Screenshot previews", true),
        (Music, "Song and artist", false),
        (Wifi, "Wi-Fi network name", true),
        (Antigravity, "Antigravity task text", true),
        (Dictation, "Last dictated text", true),
        (Apps, "Apps using your mic or camera", true)
    };

    public static bool IsOn => SettingsService.Instance.PrivacyMode;

    public static bool HidesByChoice(string area) =>
        SettingsService.Instance.PrivacyHides.TryGetValue(area, out bool hide) ? hide : DefaultFor(area);

    // True while privacy mode is on and set to hide this area.
    public static bool Hides(string area) => IsOn && HidesByChoice(area);

    private static bool DefaultFor(string area)
    {
        foreach (var (a, _, d) in Areas) if (a == area) return d;
        return true;
    }
}
