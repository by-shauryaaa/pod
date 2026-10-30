using System.Collections.Generic;

namespace AgyPet.Views.PodSettings;

public static class SettingsSearchIndex
{
    public static readonly IReadOnlyList<(string PageId, string? Anchor, string Text)> Entries = new List<(string, string?, string)>
    {
        // Overview
        ("overview", "mods", "Mods"),
        ("overview", "mods", "Enable Calendar"),
        ("overview", "mods", "Enable Music"),
        ("overview", "mods", "Enable Pomodoro"),
        ("overview", "mods", "Enable Screenshots"),
        ("overview", "mods", "Enable Downloads"),
        ("overview", "mods", "Enable Wi-Fi sign-in"),
        ("overview", "mods", "Enable Weather"),
        ("overview", "mods", "Enable Antigravity"),

        // Always-on display
        ("aod", "minis", "Minis"),
        ("aod", "minis", "Date & time mini"),
        ("aod", "minis", "Battery mini"),
        ("aod", "minis", "Reorder minis"),
        ("aod", "behaviour", "Behaviour"),
        ("aod", "behaviour", "Show the AOD"),
        ("aod", "behaviour", "Trigger"),

        // Pod & tray
        ("pod", "position", "Where the pod sits"),
        ("pod", "position", "Position"),
        ("pod", "position", "Allow dragging"),
        ("pod", "behaviour", "Close when you leave"),
        ("pod", "behaviour", "Leave delay"),
        ("pod", "behaviour", "Opacity"),
        ("pod", "appearance", "Appearance"),
        ("pod", "appearance", "Theme"),
        ("pod", "tray", "Tray icon"),
        ("pod", "tray", "Show icon in system tray"),
        ("pod", "tray", "Clicking the tray icon"),
        ("pod", "tray", "Launch at startup"),

        // Calendar
        ("calendar", "google", "Google access"),
        ("calendar", "google", "Client ID"),
        ("calendar", "google", "Client secret"),
        ("calendar", "google", "Import client file"),
        ("calendar", "accounts", "Accounts"),
        ("calendar", "display", "Display"),
        ("calendar", "display", "When events appear"),
        ("calendar", "display", "Show declining events"),
        ("calendar", "display", "Hide events you declined"),
        ("calendar", "reminders", "Reminders"),
        ("calendar", "reminders", "Remind 5 minutes before"),
        ("calendar", "privacy", "Privacy"),

        // Music
        ("music", "media", "Media"),
        ("music", "media", "Apps"),
        ("music", "media", "Album art ring"),
        ("music", "lastfm", "Last.fm scrobbling"),
        ("music", "lastfm", "Scrobbler API account"),
        ("music", "privacy", "Privacy"),

        // Pomodoro
        ("pomodoro", "session", "Current session"),
        ("pomodoro", "durations", "Durations"),
        ("pomodoro", "durations", "Focus duration"),
        ("pomodoro", "durations", "Short break"),
        ("pomodoro", "durations", "Long break"),
        ("pomodoro", "between", "Between sessions"),
        ("pomodoro", "between", "Auto-start breaks"),
        ("pomodoro", "between", "Auto-start focus"),
        ("pomodoro", "mini", "Mini"),

        // Screenshots
        ("screenshots", "location", "Location"),
        ("screenshots", "location", "Screenshot folder"),
        ("screenshots", "privacy", "Privacy"),
        ("screenshots", "mini", "Mini"),

        // Downloads
        ("downloads", "folder", "Folder"),
        ("downloads", "folder", "Downloads folder"),
        ("downloads", "rules", "File rules"),
        ("downloads", "rules", "Hide partial downloads"),
        ("downloads", "mini", "Mini"),

        // Wi-Fi sign-in (captiveportal)
        ("captiveportal", "detection", "Sign-in detection"),
        ("captiveportal", "detection", "Check for captive portals"),
        ("captiveportal", "network", "Network"),
        ("captiveportal", "mini", "Mini"),

        // Weather
        ("weather", "weather", "Weather"),
        ("weather", "weather", "Weather location"),

        // Antigravity
        ("antigravity", "card", "Card"),
        ("antigravity", "card", "Approve in the pod"),
        ("antigravity", "card", "Steps shown while working"),
        ("antigravity", "hooks", "Integration"),
        ("antigravity", "hooks", "Antigravity hooks"),
        ("antigravity", "records", "Recent runs"),

        // Privacy & data
        ("privacy", "privacy", "Privacy mode"),
        ("privacy", "privacy", "Shortcut"),
        ("privacy", "notifications", "Windows notifications"),
        ("privacy", "notifications", "Do not disturb"),
        ("privacy", "storage", "Google accounts"),
        ("privacy", "storage", "Last.fm key"),
        ("privacy", "storage", "Cache and logs"),

        // About & updates
        ("about", "updates", "Updates"),
        ("about", "updates", "Check for updates"),
        ("about", "links", "Links"),
        ("about", "links", "Website"),
        ("about", "links", "Privacy policy"),
        ("about", "links", "Licences"),
        ("about", "advanced", "Advanced"),
        ("about", "advanced", "Settings file"),
        ("about", "advanced", "Error logs"),
        ("about", "advanced", "Developer mode"),
        ("about", "advanced", "Classic settings"),
        ("about", "advanced", "Reset settings"),
    };
}
