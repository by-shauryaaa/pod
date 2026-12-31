using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace AgyPet.Config;

public enum TrayClickAction
{
    Aod,
    Drawer
}

public class AppConfigData
{
    public static readonly int[] PodLeaveDelayChoices = { 500, 1000, 2000, 3000 };

    // Placement & scaling
    public double UiScale { get; set; } = 0.6;
    public double XFraction { get; set; } = 0.5; // 0.5 = center of monitor
    public int MonitorIndex { get; set; } = 0;
    public double Left { get; set; } = -1;
    public double Top { get; set; } = -1;

    // Feature settings
    public bool EnableNativeApprovals { get; set; } = true;
    public int MaxVisibleFeedSteps { get; set; } = 6;
    public int LongTaskToastThresholdSeconds { get; set; } = 120; // 2 minutes
    public int InactiveConversationRetentionMinutes { get; set; } = 10;
    public int DecisionLogRetentionDays { get; set; } = 7;
    public bool EnableDecisionLogging { get; set; } = true;
    // pod shows things in the pod; Windows notifications are opt-in (master switch and each mod's own).
    public bool EnableToasts { get; set; } = false;
    public bool ToastDoNotDisturb { get; set; } = false;
    // 1 = notifications default to off. Configs saved before it existed are moved to off once (see PetConfig.Load).
    public int NotificationDefaults { get; set; } = 1;
    public bool EnableDangerousCommandWarnings { get; set; } = true;

    // Settings window additions
    public bool ShowTrayIcon { get; set; } = true;
    public double Opacity { get; set; } = 1.0;
    public string PositionPreset { get; set; } = "Top centre";
    public bool AllowDragging { get; set; } = true;
    public bool EnableAntigravity { get; set; } = true;
    public bool AntigravityAnimatedGradient { get; set; } = true;
    public string Theme { get; set; } = "System"; // System, Light, Dark

    // Settings redesign additions (§3.1, §3.2, §3.4)
    public int PodLeaveDelayMs { get; set; } = 1000;
    [JsonConverter(typeof(JsonStringEnumConverter<TrayClickAction>))]
    public TrayClickAction TrayClickAction { get; set; } = TrayClickAction.Aod;
    public bool DeveloperMode { get; set; } = false;

    // 0 until the first-run setup (the pod's hello and the setup window) has finished; configs from before it existed count as done.
    public int SetupVersion { get; set; }
    public const int CurrentSetupVersion = 1;

    // Settings → Pod & tray.
    public bool HideInFullscreen { get; set; } = true;
    [JsonConverter(typeof(JsonStringEnumConverter<AnimationMode>))]
    public AnimationMode AnimationMode { get; set; } = AnimationMode.FollowWindows;
    // The display the pod lives on, by its Windows device name ("\\.\DISPLAY2"); empty = the main display.
    public string Display { get; set; } = "";

    // Settings → Antigravity.
    public bool AntigravityHideWhenIdle { get; set; } = true;
    public bool AntigravityApprovalToasts { get; set; } = false;

    // Settings → Privacy & data: app-wide privacy mode and what it hides, by area (see Utils/PodPrivacy).
    public bool PrivacyMode { get; set; } = false;
    public string PrivacyHotkey { get; set; } = "Ctrl+Alt+Shift+B";
    // 1 = privacy mode and shortcut live at top level rather than under Calendar.
    public int PrivacyDefaults { get; set; } = 1;
    public Dictionary<string, bool> PrivacyHides { get; set; } = new();

    // Settings → About & updates.
    public bool CheckForUpdates { get; set; } = false;
    public DateTime? LastUpdateCheckUtc { get; set; }
    public string? LatestVersion { get; set; }
    public string? LatestVersionUrl { get; set; }

    // Calendar module
    public CalendarSettings Calendar { get; set; } = new();

    // Captive Portal module
    // Only read, to carry it over to SystemMod. Kept in the file so an older pod still finds its settings.
    public CaptivePortalSettings CaptivePortal { get; set; } = new();
    public SystemModSettings SystemMod { get; set; } = new();

    // Pomodoro module
    public PomodoroSettings Pomodoro { get; set; } = new();
    public DownloadsSettings Downloads { get; set; } = new();
    public ScreenshotsSettings Screenshots { get; set; } = new();
    public FilesSettings Files { get; set; } = new();
    public MusicSettings Music { get; set; } = new();
    public ScrobblerSettings Scrobbler { get; set; } = new();
    public DictationSettings Dictation { get; set; } = new();

    // Always-on display
    public AodSettings Aod { get; set; } = new();
    // Settings → Festive.
    public SnowSettings Snow { get; set; } = new();
    public FestiveSettings Festive { get; set; } = new();
    // Settings → Edge light.
    public EdgeLightSettings EdgeLight { get; set; } = new();

    // Preserve unknown keys from older or newer versions
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public enum AnimationMode { FollowWindows, Reduced, Off }

public static class PetConfig
{
    // Tests point configuration at a temporary file so they never touch the user's settings.
    public static string? PathOverride { get; set; }

    public static string GetConfigPath()
    {
        if (PathOverride != null) return PathOverride;
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string newPath = Path.Combine(appData, "agPod", "config.json");
        if (File.Exists(newPath)) return newPath;
        string legacyPath = Path.Combine(appData, "AgyPet", "config.json");
        if (File.Exists(legacyPath))
        {
            // Migrate legacy file to new path
            try
            {
                string dir = Path.GetDirectoryName(newPath)!;
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.Copy(legacyPath, newPath, overwrite: false);
                return newPath;
            }
            catch { return legacyPath; }
        }
        return newPath;
    }

    public static AppConfigData Load()
    {
        try
        {
            string path = GetConfigPath();
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                var data = JsonSerializer.Deserialize<AppConfigData>(json);
                if (data != null)
                {
                    data.CaptivePortal ??= new();
                    data.SystemMod ??= new();
                    data.Downloads ??= new();
                    data.Screenshots ??= new();
                    data.Files ??= new();
                    data.Music ??= new();
                    data.Music.Normalize();
                    data.Scrobbler ??= new();
                    data.Scrobbler.Normalize();
                    data.Dictation ??= new DictationSettings();
                    data.Dictation.Normalize();
                    data.Aod ??= new();
                    data.Aod.Normalize();
                    data.Snow ??= new();
                    data.Snow.Normalize();
                    data.Festive ??= new();
                    data.Festive.Normalize();
                    data.EdgeLight ??= new();
                    data.EdgeLight.Normalize();
                    if (!AppConfigData.PodLeaveDelayChoices.Contains(data.PodLeaveDelayMs)) data.PodLeaveDelayMs = 1000;
                    if (!Enum.IsDefined(data.TrayClickAction)) data.TrayClickAction = TrayClickAction.Aod;
                    if (!Enum.IsDefined(data.AnimationMode)) data.AnimationMode = AnimationMode.FollowWindows;
                    data.Display ??= "";
                    data.PrivacyHotkey ??= "";
                    data.PrivacyHides ??= new();
                    bool saveNeeded = false;
                    if (!json.Contains("\"SystemMod\"", StringComparison.Ordinal))
                    {
                        // Wi-Fi sign-in used to be a mod of its own.
                        data.SystemMod.Enabled = data.CaptivePortal.Enabled;
                        data.SystemMod.OpenSignInPage = data.CaptivePortal.AutoOpen;
                        saveNeeded = true;
                    }
                    if (!json.Contains("\"SetupVersion\"", StringComparison.Ordinal))
                    {
                        // Someone already using pod: don't show them the first-run setup.
                        data.SetupVersion = AppConfigData.CurrentSetupVersion;
                        saveNeeded = true;
                    }
                    if (!json.Contains("\"NotificationDefaults\"", StringComparison.Ordinal))
                    {
                        // Notifications used to be on by default; turn them all off once, then keep whatever the user picks.
                        data.EnableToasts = false;
                        (data.Calendar ??= new()).ToastsEnabled = false;
                        (data.Pomodoro ??= new()).NotificationsEnabled = false;
                        data.Downloads.NotificationsEnabled = false;
                        data.NotificationDefaults = 1;
                        saveNeeded = true;
                    }
                    if (!json.Contains("\"PrivacyDefaults\"", StringComparison.Ordinal))
                    {
                        // Privacy mode and its shortcut used to live inside CalendarSettings; migrate them once.
                        var calExt = data.Calendar?.ExtensionData;
                        if (calExt != null)
                        {
                            if (calExt.Remove("PrivacyMode", out var pm) && pm.ValueKind is JsonValueKind.True or JsonValueKind.False)
                                data.PrivacyMode = pm.GetBoolean();
                            if (calExt.Remove("PrivacyHotkey", out var ph) && ph.ValueKind == JsonValueKind.String)
                                data.PrivacyHotkey = ph.GetString() ?? "";
                        }
                        data.PrivacyDefaults = 1;
                        saveNeeded = true;
                    }
                    if (saveNeeded) Save(data);
                    return data;
                }
            }
        }
        catch
        {
            // fallback to defaults on corrupt/inaccessible file
        }
        return new AppConfigData();
    }

    public static void Save(AppConfigData data)
    {
        try
        {
            string path = GetConfigPath();
            string dir = Path.GetDirectoryName(path)!;
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tempFile = Path.Combine(dir, $"{Guid.NewGuid():N}.tmp");
            string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(tempFile, json);
            Replace(tempFile, path);
        }
        catch
        {
            // fallback
        }
    }

    // A virus scan can hold either file for a moment, which used to lose the save.
    internal static void Replace(string from, string to)
    {
        for (int tries = 1; ; tries++)
        {
            try { File.Move(from, to, overwrite: true); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (tries < 6) { System.Threading.Thread.Sleep(10 * tries); continue; }
                try { File.Delete(from); } catch { }
                return;
            }
        }
    }

    public static void SavePosition(double xFraction, int monitorIndex, double left, double top, double uiScale = 0.6)
    {
        // Preserve all existing settings rather than overwriting with defaults
        var data = Load();
        data.XFraction = xFraction;
        data.MonitorIndex = monitorIndex;
        data.Left = left;
        data.Top = top;
        data.UiScale = uiScale;
        Save(data);
    }

    public static void Save(double left, double top)
    {
        SavePosition(0.5, 0, left, top, 0.6);
    }

    public static void Save(double xFraction, int monitorIndex, double left, double top, double uiScale = 0.6)
    {
        SavePosition(xFraction, monitorIndex, left, top, uiScale);
    }
}
