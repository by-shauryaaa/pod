using System.Collections.Generic;
using System.Linq;
using AgyPet.Config;

namespace AgyPet.Views.PodSettings;

public static class SettingsSearchIndex
{
    // What search offers: Calendar's own page only exists while it is available.
    public static IEnumerable<(string PageId, string? Anchor, string Text)> Available =>
        Entries.Where(e => (e.PageId != "calendar" || SettingsService.Instance.CalendarAvailable)
            && ((e.PageId, e.Anchor) != ("system", "power") || Native.BatteryStatus.HasBattery));

    public static readonly IReadOnlyList<(string PageId, string? Anchor, string Text)> Entries = new List<(string, string?, string)>
    {
        // Overview
        ("overview", "mods", "Mods"),
        ("overview", "mods", "Enable Calendar"),
        ("overview", "mods", "Enable Music"),
        ("overview", "mods", "Enable Pomodoro"),
        ("overview", "mods", "Enable Files"),
        ("overview", "mods", "Enable System"),
        ("overview", "mods", "Enable Weather"),
        ("overview", "mods", "Enable Antigravity"),

        // Always-on display
        ("aod", "minis", "Minis"),
        ("aod", "minis", "Date & time mini"),
        ("aod", "minis", "Battery mini"),
        ("aod", "minis", "Edge light mini"),
        ("aod", "minis", "Reorder minis"),
        ("aod", "behaviour", "Behaviour"),
        ("aod", "behaviour", "Show the AOD"),
        ("aod", "behaviour", "Trigger"),
        ("aod", "behaviour", "Open the AOD over a mod card"),
        ("aod", "behaviour", "AOD opacity"),
        ("aod", "behaviour", "Transparency"),
        ("aod", "behaviour", "Burn-in protection"),

        // Pod & tray
        ("pod", "position", "Where the pod sits"),
        ("pod", "position", "Position"),
        ("pod", "position", "Allow dragging"),
        ("pod", "position", "Display"),
        ("pod", "position", "Monitor"),
        ("pod", "behaviour", "Close when you leave"),
        ("pod", "behaviour", "Leave delay"),
        ("pod", "behaviour", "Opacity"),
        ("pod", "behaviour", "Hide during full-screen apps"),
        ("pod", "behaviour", "Animations"),
        ("pod", "appearance", "Appearance"),
        ("pod", "appearance", "Theme"),
        ("pod", "tray", "Tray icon"),
        ("pod", "tray", "Show icon in system tray"),
        ("pod", "tray", "Clicking the tray icon"),
        ("pod", "tray", "Launch at startup"),
        // Edge light
        ("edgelight", "edgelight", "Edge light"),
        ("edgelight", "edgelight", "Ring light"),
        ("edgelight", "edgelight", "Video call lighting"),
        ("edgelight", "edgelight", "Camera"),
        ("edgelight", "edgelight", "Edge light brightness"),
        ("edgelight", "edgelight", "Edge light warmth"),
        ("edgelight", "edgelight", "Edge light width"),
        ("edgelight", "edgelight", "Move out of the way"),
        // Festive
        ("festive", "snow", "Snow"),
        ("festive", "snow", "Let it snow"),
        ("festive", "snow", "Christmas"),
        ("festive", "snow", "Snow intensity"),
        ("festive", "snow", "Snow fall speed"),
        ("festive", "snow", "Where snow falls"),
        ("festive", "snow", "Snow settles on the pod"),
        ("festive", "snow", "Snow settles on the taskbar"),
        ("festive", "snow", "Frost and icicles"),
        ("festive", "snow", "Snow on battery"),
        ("festive", "ultra", "Ultra Festive"),
        ("festive", "ultra", "Christmas lights"),
        ("festive", "ultra", "Snowman"),
        ("festive", "ultra", "Santa"),
        ("festive", "ultra", "Lights for Christmas songs"),
        ("festive", "ultra", "Dune & Doomsday"),
        ("festive", "ultra", "New Year fireworks"),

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
        ("music", "boost", "Volume boost"),
        ("music", "boost", "Allow boost past 100%"),
        ("music", "lastfm", "Last.fm scrobbling"),
        ("music", "lastfm", "Scrobbler API account"),
        ("music", "lastfm", "Show Scrobbled in the pod"),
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

        // Dictation
        ("dictation", "model", "Speech model"),
        ("dictation", "model", "Download the speech model"),
        ("dictation", "shortcut", "Dictation shortcut"),
        ("dictation", "shortcut", "Double-tap for hands-free"),
        ("dictation", "shortcut", "Hands-free shortcut"),
        ("dictation", "look", "Big mouth or Lines"),
        ("dictation", "text", "Copy text that couldn\u2019t be typed"),
        ("dictation", "text", "Remember recent dictations"),
        ("dictation", "text", "Dictation history"),
        ("dictation", "talk", "Microphone"),
        ("dictation", "talk", "Pause music while you talk"),
        ("dictation", "talk", "Off in full-screen apps"),
        ("dictation", "talk", "Keep ready"),
        ("dictation", "words", "My words"),
        ("dictation", "words", "Always replace"),
        ("dictation", "words", "Tidy up \u201Cuh\u201D and \u201Cum\u201D"),
        ("dictation", "mini", "Dictate mini"),
        ("dictation", "privacy", "Your voice stays on this PC"),

        // Files
        ("files", "downloads", "Downloads"),
        ("files", "downloads", "Downloads folder"),
        ("files", "downloads", "Show when a download finishes"),
        ("files", "downloads", "Notify when a download finishes"),
        ("files", "downloads", "Recent Downloads mini"),
        ("files", "screenshots", "Screenshots"),
        ("files", "screenshots", "Screenshots folder"),
        ("files", "screenshots", "Capture mini"),
        ("files", "screenshots", "Recent Screenshots mini"),
        ("files", "privacy", "Your files stay on this PC"),

        // System
        ("system", "keys", "Caps Lock"),
        ("system", "keys", "Num Lock"),
        ("system", "power", "Plugged in or unplugged"),
        ("system", "power", "Battery low"),
        ("system", "power", "Battery saver"),
        ("system", "power", "Fully charged"),
        ("system", "wifi", "Wi-Fi sign-in"),
        ("system", "wifi", "Open the sign-in page automatically"),
        ("system", "wifi", "No internet"),
        ("system", "wifi", "Airplane mode"),
        ("system", "wifi", "Network status"),
        ("system", "devices", "Microphone in use"),
        ("system", "devices", "Camera in use"),
        ("system", "updates", "Restart needed for an update"),
        ("system", "mini", "Wi-Fi mini"),

        // Weather
        ("weather", "weather", "Weather"),
        ("weather", "weather", "Weather location"),

        // Antigravity
        ("antigravity", "card", "Card"),
        ("antigravity", "card", "Approve in the pod"),
        ("antigravity", "card", "Steps shown while working"),
        ("antigravity", "card", "Hide when idle"),
        ("antigravity", "card", "Notify when a task needs approval"),
        ("antigravity", "hooks", "Integration"),
        ("antigravity", "hooks", "Antigravity hooks"),
        ("antigravity", "records", "Recent runs"),

        // Privacy & data
        ("privacy", "privacy", "Privacy mode"),
        ("privacy", "privacy", "Shortcut"),
        ("privacy", "keyboard", "Key presses"),
        ("privacy", "privacy", "What privacy mode hides"),
        ("privacy", "notifications", "Windows notifications"),
        ("privacy", "notifications", "Do not disturb"),
        ("privacy", "storage", "Google accounts"),
        ("privacy", "storage", "Last.fm key"),
        ("privacy", "storage", "Cache and logs"),
        ("privacy", "storage", "Clear cache"),
        ("privacy", "storage", "Erase everything"),

        // About & updates
        ("about", "updates", "Updates"),
        ("about", "updates", "Check for updates"),
        ("about", "updates", "Check for updates automatically"),
        ("about", "links", "Links"),
        ("about", "links", "Website"),
        ("about", "links", "Privacy policy"),
        ("about", "links", "Licences"),
        ("about", "advanced", "Advanced"),
        ("about", "advanced", "Settings file"),
        ("about", "advanced", "Error logs"),
        ("about", "advanced", "Developer mode"),
        ("about", "advanced", "Reset settings"),
    };
}
