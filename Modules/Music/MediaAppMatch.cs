namespace AgyPet.Modules.Music;

// A visible top-level window, as far as matching a media session to its app needs.
public sealed record AppWindowInfo(IntPtr Handle, uint ProcessId, string ProcessName, string? PackageFamily, string Title);

// Rules that tie a media session's AppUserModelID to processes (for the volume ring) and windows (for the card click).
// Pure, so the rules are tested without real apps.
public static class MediaAppMatch
{
    // AUMIDs browsers use for their media sessions, and the exe that plays the audio.
    private static readonly Dictionary<string, string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Chrome"] = "chrome", ["MSEdge"] = "msedge", ["Brave"] = "brave", ["Firefox"] = "firefox",
        ["Opera"] = "opera", ["Vivaldi"] = "vivaldi", ["Zen"] = "zen", ["Arc"] = "arc",
    };

    public sealed record AppIdentity(string? Exe, string? PackageFamily, bool Hashed);

    // A hashed AUMID is stable per install, so the process it was last found in is reused while its song
    // isn't in any window title (a background browser tab).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> LearnedProcesses = new(StringComparer.OrdinalIgnoreCase);

    public static AppIdentity Parse(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return new(null, null, false);
        int bang = appId.IndexOf('!');
        if (bang > 0) return new(null, appId[..bang], false);
        string name = appId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? appId[..^4] : appId;
        if (Browsers.TryGetValue(name, out string? browser)) return new(browser, null, false);
        // Firefox-family and some PWAs register a hash of the install path instead of a name.
        if (name.Length >= 12 && name.All(Uri.IsHexDigit)) return new(null, null, true);
        return new(System.IO.Path.GetFileName(name), null, false);
    }

    public static bool IsProcess(AppIdentity app, string processName, string? packageFamily) =>
        app.PackageFamily != null
            ? string.Equals(app.PackageFamily, packageFamily, StringComparison.OrdinalIgnoreCase)
            : app.Exe != null && string.Equals(app.Exe, processName, StringComparison.OrdinalIgnoreCase);

    // The app's window to bring forward. A window whose title names the song wins (the right browser window,
    // and the only way to find an app with a hashed AUMID); otherwise the app's first window.
    public static AppWindowInfo? BestWindow(string appId, string trackTitle, IReadOnlyList<AppWindowInfo> windows)
    {
        var app = Parse(appId);
        bool Titled(AppWindowInfo w) => trackTitle.Length >= 3 && w.Title.Contains(trackTitle, StringComparison.OrdinalIgnoreCase);
        if (app.Hashed)
        {
            var titled = windows.FirstOrDefault(Titled);
            if (titled != null) { LearnedProcesses[appId] = titled.ProcessName; return titled; }
            if (!LearnedProcesses.TryGetValue(appId, out string? learned)) return null;
            app = new AppIdentity(learned, null, false);
        }
        var own = windows.Where(w => IsProcess(app, w.ProcessName, w.PackageFamily)).ToList();
        return own.FirstOrDefault(Titled) ?? own.FirstOrDefault();
    }

    // Which audio-session processes belong to the app. A hashed AUMID borrows the process of the window
    // whose title names the song; null when nothing identifies the app.
    public static Func<string, string?, bool>? ProcessFilter(string appId, string trackTitle, IReadOnlyList<AppWindowInfo> windows)
    {
        var app = Parse(appId);
        if (app.Hashed)
        {
            var window = BestWindow(appId, trackTitle, windows);
            if (window != null) app = new AppIdentity(window.ProcessName, window.PackageFamily, false);
            else if (LearnedProcesses.TryGetValue(appId, out string? learned)) app = new AppIdentity(learned, null, false);
            else return null;
        }
        if (app.Exe == null && app.PackageFamily == null) return null;
        return (process, family) => IsProcess(app, process, family);
    }
}
