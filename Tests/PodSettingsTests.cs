using System.Windows;
using System.Windows.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Modules.Minis;
using AgyPet.State;
using AgyPet.Views.PodSettings;

namespace AgyPet.Tests;

public static class PodSettingsTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Run()
    {
        TestNormalizePageId();
        TestConfigDefaultsAndRoundTrip();
        TestDecideTrayClick();
        TestMiniRegistryOrdered();
        TestPodPause();
        TestContrastRatios();
        TestSettingsSearchIndex();
        TestCalendarGate();
        TestNotificationDefaults();
        TestSettingsFeatures();
        Console.WriteLine("PodSettingsTests passed.");
    }

    // The settings that used to be "Soon" placeholders.
    private static void TestSettingsFeatures()
    {
        var c = new AppConfigData();
        Check(c.HideInFullscreen && c.AnimationMode == AnimationMode.FollowWindows && c.Display == "" && c.AntigravityHideWhenIdle
            && !c.AntigravityApprovalToasts && !c.CheckForUpdates && c.Aod.Opacity == 100 && c.Aod.BurnIn && c.Scrobbler.ShowFlash,
            "new settings have their defaults");
        var aod = new AodSettings { Opacity = 5 };
        aod.Normalize();
        Check(aod.Opacity == AodSettings.MinOpacity, "AOD opacity is clamped");

        // Update check: untrusted JSON; only a newer version with an https link offers a download.
        var current = new Version(1, 0, 0);
        var newer = AgyPet.Utils.UpdateCheck.Parse("{\"version\":\"1.2.0\",\"url\":\"https://example.com/agPod-Setup.exe\"}", current);
        Check(newer.Outcome == AgyPet.Utils.UpdateCheck.Outcome.Available && newer.Url == "https://example.com/agPod-Setup.exe", "a newer version is offered");
        var http = AgyPet.Utils.UpdateCheck.Parse("{\"version\":\"1.2.0\",\"url\":\"http://example.com/x.exe\"}", current);
        Check(http.Url == AgyPet.Modules.Calendar.GoogleSetupGuide.HomepageUrl, "a non-https link falls back to the website");
        Check(AgyPet.Utils.UpdateCheck.Parse("{\"version\":\"1.0.0\"}", current).Outcome == AgyPet.Utils.UpdateCheck.Outcome.UpToDate, "the same version is up to date");
        Check(AgyPet.Utils.UpdateCheck.Parse("not json", current).Outcome == AgyPet.Utils.UpdateCheck.Outcome.Failed, "garbage fails safely");
        Check(AgyPet.Utils.UpdateCheck.Parse("{\"version\":7}", current).Outcome == AgyPet.Utils.UpdateCheck.Outcome.Failed, "a non-string version fails safely");

        // Beta builds: told about the finished version of the same number, but not about the beta they already have.
        const string final = "{\"version\":\"1.0.0\"}", beta = "{\"version\":\"1.0.0\",\"beta\":true}";
        Check(AgyPet.Utils.UpdateCheck.Parse(final, current, currentBeta: true).Outcome == AgyPet.Utils.UpdateCheck.Outcome.Available, "a beta is offered the finished version");
        Check(AgyPet.Utils.UpdateCheck.Parse(beta, current, currentBeta: true).Outcome == AgyPet.Utils.UpdateCheck.Outcome.UpToDate, "a beta is not offered itself");
        Check(AgyPet.Utils.UpdateCheck.Parse(beta, current).Outcome == AgyPet.Utils.UpdateCheck.Outcome.UpToDate, "the finished version is not offered its beta");
        var fromPreview = AgyPet.Utils.UpdateCheck.Parse(beta, new Version(0, 9, 1));
        Check(fromPreview.Outcome == AgyPet.Utils.UpdateCheck.Outcome.Available && fromPreview.Version == "1.0.0 beta", "an older build is offered the beta by name");
        Check(AgyPet.Utils.UpdateCheck.Label == "1.0.0 beta" && AgyPet.Utils.UpdateCheck.IsNewer("1.0.0") && !AgyPet.Utils.UpdateCheck.IsNewer("1.0.0 beta") && !AgyPet.Utils.UpdateCheck.IsNewer("0.9.1"), "this build is 1.0.0 beta");

        // Privacy areas: nothing hides while privacy mode is off; each area follows its own switch.
        var s = SettingsService.Instance;
        bool privacyBefore = s.PrivacyMode;
        try
        {
            s.PrivacyMode = false;
            Check(!AgyPet.Utils.PodPrivacy.Hides(AgyPet.Utils.PodPrivacy.Downloads), "privacy mode off hides nothing");
            s.PrivacyMode = true;
            Check(AgyPet.Utils.PodPrivacy.Hides(AgyPet.Utils.PodPrivacy.Downloads) && !AgyPet.Utils.PodPrivacy.Hides(AgyPet.Utils.PodPrivacy.Music),
                "privacy mode hides the default areas");
            s.SetPrivacyHide(AgyPet.Utils.PodPrivacy.Music, true);
            s.SetPrivacyHide(AgyPet.Utils.PodPrivacy.Downloads, false);
            Check(AgyPet.Utils.PodPrivacy.Hides(AgyPet.Utils.PodPrivacy.Music) && !AgyPet.Utils.PodPrivacy.Hides(AgyPet.Utils.PodPrivacy.Downloads),
                "each area follows its switch");
        }
        finally
        {
            s.SetPrivacyHide(AgyPet.Utils.PodPrivacy.Music, false);
            s.SetPrivacyHide(AgyPet.Utils.PodPrivacy.Downloads, true);
            s.PrivacyMode = privacyBefore;
        }

        // Privacy migration: legacy Calendar.PrivacyMode and Calendar.PrivacyHotkey move to top level once.
        var savedCfgPath = PetConfig.PathOverride;
        string legacyPrivacyJson = Path.Combine(Path.GetTempPath(), $"agpod-privacy-mig-{Guid.NewGuid():N}.json");
        try
        {
            PetConfig.PathOverride = legacyPrivacyJson;
            File.WriteAllText(legacyPrivacyJson, "{\"Calendar\":{\"PrivacyMode\":true,\"PrivacyHotkey\":\"Ctrl+Shift+P\"}}");
            var migrated = PetConfig.Load();
            Check(migrated.PrivacyMode && migrated.PrivacyHotkey == "Ctrl+Shift+P", "legacy Calendar privacy settings migrate to top level");
            string savedText = File.ReadAllText(legacyPrivacyJson);
            Check(savedText.Contains("\"PrivacyDefaults\"") && (migrated.Calendar.ExtensionData == null || !migrated.Calendar.ExtensionData.ContainsKey("PrivacyMode")),
                "legacy Calendar privacy keys are stripped after migration");
        }
        finally
        {
            PetConfig.PathOverride = savedCfgPath;
            if (File.Exists(legacyPrivacyJson)) File.Delete(legacyPrivacyJson);
        }

        // Animations.
        var modeBefore = s.AnimationMode;
        try
        {
            s.AnimationMode = AnimationMode.Off;
            Check(!AgyPet.Controls.PodMotion.Morphs && !AgyPet.Controls.PodMotion.Decorative, "Off makes everything instant");
            s.AnimationMode = AnimationMode.Reduced;
            Check(AgyPet.Controls.PodMotion.Morphs && !AgyPet.Controls.PodMotion.Decorative, "Reduced keeps morphs and drops decoration");
        }
        finally { s.AnimationMode = modeBefore; }

        // Displays: at least one, exactly one main display.
        var displays = AgyPet.Native.Displays.All();
        Check(displays.Count >= 1 && displays.Count(d => d.Primary) == 1 && displays[0].Primary, "displays are listed with the main one first");

        // Cache and logs: only agPod's own files, all cleared.
        string temp = Path.Combine(Path.GetTempPath(), $"agpod-data-{Guid.NewGuid():N}");
        var (roaming, legacy, local) = (AgyPet.Utils.AppDataStore.RoamingDir, AgyPet.Utils.AppDataStore.LegacyDir, AgyPet.Utils.AppDataStore.LocalDir);
        try
        {
            AgyPet.Utils.AppDataStore.RoamingDir = Path.Combine(temp, "roaming");
            AgyPet.Utils.AppDataStore.LegacyDir = Path.Combine(temp, "legacy");
            AgyPet.Utils.AppDataStore.LocalDir = Path.Combine(temp, "local");
            Directory.CreateDirectory(AgyPet.Utils.AppDataStore.RoamingDir);
            Directory.CreateDirectory(AgyPet.Utils.AppDataStore.LegacyDir);
            Directory.CreateDirectory(Path.Combine(AgyPet.Utils.AppDataStore.LocalDir, "calendar"));
            File.WriteAllText(Path.Combine(AgyPet.Utils.AppDataStore.RoamingDir, "crash.log"), "crash");
            File.WriteAllText(Path.Combine(AgyPet.Utils.AppDataStore.LegacyDir, "native-approvals.log"), "log");
            File.WriteAllText(Path.Combine(AgyPet.Utils.AppDataStore.LocalDir, "calendar", "events.json"), "{}");
            string keep = Path.Combine(AgyPet.Utils.AppDataStore.RoamingDir, "config.json");
            File.WriteAllText(keep, "{}");
            Check(AgyPet.Utils.AppDataStore.CacheAndLogSize() == 10, "cache and logs are measured");
            Check(AgyPet.Utils.AppDataStore.ClearCacheAndLogs() == 0 && AgyPet.Utils.AppDataStore.CacheAndLogSize() == 0, "cache and logs are cleared");
            Check(File.Exists(keep), "clearing keeps the settings");

            // Full uninstall purge removes credentials, configs, pomodoro state, capabilities cache, logs, startup and empty folders.
            File.WriteAllText(Path.Combine(AgyPet.Utils.AppDataStore.RoamingDir, "native-capabilities.json"), "{}");
            File.WriteAllText(Path.Combine(AgyPet.Utils.AppDataStore.LegacyDir, "config.json"), "{}");
            File.WriteAllText(Path.Combine(AgyPet.Utils.AppDataStore.LocalDir, "pomodoro.json"), "{}");
            File.WriteAllText(Path.Combine(AgyPet.Utils.AppDataStore.LocalDir, "calendar", "events.json"), "{}");
            var secrets = new AgyPet.Security.MemorySecretStore();
            AgyPet.Modules.Scrobbler.LastFm.LastFmCredentials.SaveApp(secrets, new AgyPet.Modules.Scrobbler.LastFm.LastFmApp
            {
                ApiKey = "0123456789abcdef0123456789abcdef",
                Secret = "fedcba9876543210fedcba9876543210"
            });
            AgyPet.Modules.Scrobbler.LastFm.LastFmCredentials.SaveSession(secrets, new AgyPet.Modules.Scrobbler.LastFm.LastFmSession
            {
                Key = "sk",
                Username = "u"
            });
            string recordings = AgyPet.Modules.Dictation.Recordings.Folder;
            Directory.CreateDirectory(recordings);
            File.WriteAllText(Path.Combine(recordings, "a.wav"), "sound");
            File.WriteAllText(Path.Combine(recordings, "a.txt"), "words");
            bool startupCleared = false;
            AgyPet.Utils.AppDataStore.PurgeForUninstallAsync(secrets, new System.Net.Http.HttpClient(), () => startupCleared = true).GetAwaiter().GetResult();
            Check(!Directory.Exists(recordings), "erasing everything includes dictation recordings");
            Check(startupCleared, "uninstall purge disables startup registration");
            Check(!Directory.Exists(AgyPet.Utils.AppDataStore.RoamingDir) && !Directory.Exists(AgyPet.Utils.AppDataStore.LegacyDir), "uninstall purge removes empty roaming folders");
            Check(!File.Exists(Path.Combine(AgyPet.Utils.AppDataStore.LocalDir, "pomodoro.json")) && !Directory.Exists(Path.Combine(AgyPet.Utils.AppDataStore.LocalDir, "calendar")),
                "uninstall purge removes pomodoro state and calendar cache");
            Check(AgyPet.Modules.Scrobbler.LastFm.LastFmCredentials.LoadSession(secrets) == null && AgyPet.Modules.Scrobbler.LastFm.LastFmCredentials.LoadApp(secrets) == null,
                "uninstall purge clears Last.fm secrets");

            // Crash log rotation: writes timestamped files, keeps newest MaxFiles, and AppDataStore clears them.
            var baseTime = new DateTime(2026, 12, 17, 4, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < AgyPet.Utils.CrashLog.MaxFiles + 3; i++)
            {
                AgyPet.Utils.CrashLog.Write("Test", new InvalidOperationException($"err-{i}"), dirOverride: AgyPet.Utils.AppDataStore.RoamingDir, utcNow: baseTime.AddSeconds(i));
            }
            var kept = Directory.GetFiles(AgyPet.Utils.AppDataStore.RoamingDir, "crash-*.log").OrderBy(f => f, StringComparer.Ordinal).ToArray();
            Check(kept.Length == AgyPet.Utils.CrashLog.MaxFiles, $"crash log rotation keeps at most {AgyPet.Utils.CrashLog.MaxFiles} files");
            Check(!File.ReadAllText(kept[0]).Contains("err-0") && File.ReadAllText(kept[^1]).Contains($"err-{AgyPet.Utils.CrashLog.MaxFiles + 2}"),
                "crash log rotation drops oldest and keeps newest");
            Check(AgyPet.Utils.AppDataStore.CacheAndLogFiles().Count(f => Path.GetFileName(f).StartsWith("crash-")) == AgyPet.Utils.CrashLog.MaxFiles,
                "AppDataStore enumerates rotated crash logs");
            Check(AgyPet.Utils.AppDataStore.ClearCacheAndLogs() == 0 && Directory.GetFiles(AgyPet.Utils.AppDataStore.RoamingDir, "crash-*.log").Length == 0,
                "AppDataStore clears rotated crash logs");
        }
        finally
        {
            (AgyPet.Utils.AppDataStore.RoamingDir, AgyPet.Utils.AppDataStore.LegacyDir, AgyPet.Utils.AppDataStore.LocalDir) = (roaming, legacy, local);
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }

    // agPod sends no Windows notifications unless the user turns them on; older configs are switched off once.
    private static void TestNotificationDefaults()
    {
        var fresh = new AppConfigData();
        Check(!fresh.EnableToasts && !fresh.Calendar.ToastsEnabled && !fresh.Pomodoro.NotificationsEnabled && !fresh.Downloads.NotificationsEnabled,
            "every notification is off by default");
        var savedPath = PetConfig.PathOverride;
        string tempJson = Path.Combine(Path.GetTempPath(), $"agpod-notify-{Guid.NewGuid():N}.json");
        try
        {
            PetConfig.PathOverride = tempJson;
            File.WriteAllText(tempJson, "{\"EnableToasts\":true,\"Calendar\":{\"ToastsEnabled\":true},\"Pomodoro\":{\"NotificationsEnabled\":true},\"Downloads\":{\"NotificationsEnabled\":true}}");
            var old = PetConfig.Load();
            Check(!old.EnableToasts && !old.Calendar.ToastsEnabled && !old.Pomodoro.NotificationsEnabled && !old.Downloads.NotificationsEnabled,
                "a config from before the change has its notifications turned off");
            Check(File.ReadAllText(tempJson).Contains("\"NotificationDefaults\""), "the switch-off is saved, so it happens once");
            old.EnableToasts = true; old.Pomodoro.NotificationsEnabled = true;
            PetConfig.Save(old);
            var chosen = PetConfig.Load();
            Check(chosen.EnableToasts && chosen.Pomodoro.NotificationsEnabled, "notifications the user turns back on stay on");
        }
        finally
        {
            PetConfig.PathOverride = savedPath;
            if (File.Exists(tempJson)) File.Delete(tempJson);
        }
    }

    // Calendar is "Coming soon" until Google verification; Developer mode unlocks it and the stored switch survives.
    private static void TestCalendarGate()
    {
        var s = SettingsService.Instance;
        bool dev = s.DeveloperMode, enabled = s.CalendarEnabled;
        try
        {
            var module = AgyPet.Modules.ModuleRegistry.Get("calendar")!;
            s.DeveloperMode = false;
            s.CalendarEnabled = true;
            Check(!s.CalendarAvailable && !s.CalendarActive && s.CalendarEnabled, "Calendar is unavailable without Developer mode, and its stored switch is kept");
            Check(!module.IsEnabled, "Calendar module reports itself off while unavailable");
            Check(!MiniRegistry.Providers.Any(p => p.MiniId == "calendar.today"), "Today's events mini is hidden while Calendar is unavailable");
            Check(!SettingsSearchIndex.Available.Any(e => e.PageId == "calendar"), "search hides Calendar's page while unavailable");
            s.DeveloperMode = true;
            Check(s.CalendarActive && module.IsEnabled, "Developer mode brings Calendar back");
            Check(MiniRegistry.Providers.Any(p => p.MiniId == "calendar.today"), "Today's events mini is offered again with Developer mode");
            Check(SettingsSearchIndex.Available.Any(e => e.PageId == "calendar"), "search offers Calendar's page with Developer mode");
        }
        finally
        {
            s.CalendarEnabled = enabled;
            s.DeveloperMode = dev;
        }
    }

    private static void TestNormalizePageId()
    {
        // §11.1 item 1: NormalizePageId
        Check(PodSettingsWindow.NormalizePageId(null) == ("overview", null), "null -> overview");
        Check(PodSettingsWindow.NormalizePageId("") == ("overview", null), "empty -> overview");
        Check(PodSettingsWindow.NormalizePageId("general") == ("overview", null), "general -> overview");
        Check(PodSettingsWindow.NormalizePageId("modules") == ("overview", null), "modules -> overview");
        Check(PodSettingsWindow.NormalizePageId("overview") == ("overview", null), "overview -> overview");
        Check(PodSettingsWindow.NormalizePageId("appearance") == ("pod", null), "appearance -> pod");
        Check(PodSettingsWindow.NormalizePageId("pod") == ("pod", null), "pod -> pod");
        Check(PodSettingsWindow.NormalizePageId("aod") == ("aod", null), "aod -> aod");
        Check(PodSettingsWindow.NormalizePageId("calendar") == ("calendar", null), "calendar -> calendar");
        Check(PodSettingsWindow.NormalizePageId("music") == ("music", null), "music -> music");
        Check(PodSettingsWindow.NormalizePageId("scrobbler") == ("music", "lastfm"), "scrobbler -> music/lastfm");
        Check(PodSettingsWindow.NormalizePageId("pomodoro") == ("pomodoro", null), "pomodoro -> pomodoro");
        Check(PodSettingsWindow.NormalizePageId("screenshots") == ("files", "screenshots"), "screenshots -> files, at Screenshots");
        Check(PodSettingsWindow.NormalizePageId("downloads") == ("files", "downloads"), "downloads -> files, at Downloads");
        Check(PodSettingsWindow.NormalizePageId("files") == ("files", null) && PodSettingsWindow.NormalizePageId("files-circle") == ("files", null), "files -> files");
        Check(PodSettingsWindow.NormalizePageId("captiveportal") == ("system", "wifi"), "captiveportal -> system, at Wi-Fi");
        Check(PodSettingsWindow.NormalizePageId("wifi") == ("system", "wifi") && PodSettingsWindow.NormalizePageId("system") == ("system", null), "wifi -> system");
        Check(PodSettingsWindow.NormalizePageId("weather") == ("weather", null), "weather -> weather");
        Check(PodSettingsWindow.NormalizePageId("antigravity") == ("antigravity", null), "antigravity -> antigravity");
        Check(PodSettingsWindow.NormalizePageId("privacy") == ("privacy", null), "privacy -> privacy");
        Check(PodSettingsWindow.NormalizePageId("about") == ("about", null), "about -> about");
        Check(PodSettingsWindow.NormalizePageId("demo") == ("about", null), "demo -> about");
        Check(PodSettingsWindow.NormalizePageId("random_page_123") == ("overview", null), "unknown -> overview");
    }

    private static void TestConfigDefaultsAndRoundTrip()
    {
        // §11.1 item 2: defaults
        var fresh = new AppConfigData();
        Check(fresh.PodLeaveDelayMs == 1000, "Default PodLeaveDelayMs == 1000");
        Check(fresh.TrayClickAction == TrayClickAction.Aod, "Default TrayClickAction == Aod");
        Check(fresh.DeveloperMode == false, "Default DeveloperMode == false");

        string tempJson = Path.Combine(Path.GetTempPath(), $"pod_settings_test_{Guid.NewGuid():N}.json");
        var savedPath = PetConfig.PathOverride;
        try
        {
            PetConfig.PathOverride = tempJson;

            // Round-trip
            fresh.PodLeaveDelayMs = 2000;
            fresh.TrayClickAction = TrayClickAction.Drawer;
            fresh.DeveloperMode = true;
            PetConfig.Save(fresh);

            var loaded = PetConfig.Load();
            Check(loaded.PodLeaveDelayMs == 2000, "Round-trip PodLeaveDelayMs");
            Check(loaded.TrayClickAction == TrayClickAction.Drawer, "Round-trip TrayClickAction");
            Check(loaded.DeveloperMode == true, "Round-trip DeveloperMode");

            // Invalid leave delay normalises to 1000
            File.WriteAllText(tempJson, "{\"PodLeaveDelayMs\": 9999, \"TrayClickAction\": \"UnknownValue\"}");
            var normalized = PetConfig.Load();
            Check(normalized.PodLeaveDelayMs == 1000, "Invalid PodLeaveDelayMs normalises to 1000");
            Check(normalized.TrayClickAction == TrayClickAction.Aod, "Unknown TrayClickAction normalises to Aod");
        }
        finally
        {
            PetConfig.PathOverride = savedPath;
            if (File.Exists(tempJson)) File.Delete(tempJson);
        }
    }

    private static void TestDecideTrayClick()
    {
        // §11.1 item 3: DecideTrayClick
        var cfg = new AppConfigData();

        // Drawer -> OpenDrawer
        cfg.TrayClickAction = TrayClickAction.Drawer;
        Check(MainWindow.DecideTrayClick(cfg) == MainWindow.TrayClickResult.OpenDrawer, "Drawer action -> OpenDrawer");

        // Aod with AOD off -> None
        cfg.TrayClickAction = TrayClickAction.Aod;
        cfg.Aod.Enabled = false;
        Check(MainWindow.DecideTrayClick(cfg) == MainWindow.TrayClickResult.None, "Aod action with AOD off -> None");

        // Aod with trigger Always -> None
        cfg.Aod.Enabled = true;
        cfg.Aod.Trigger = AodTrigger.Always;
        Check(MainWindow.DecideTrayClick(cfg) == MainWindow.TrayClickResult.None, "Aod action with trigger Always -> None");

        // Aod with trigger TopCentre -> TogglePeek
        cfg.Aod.Trigger = AodTrigger.TopCentre;
        Check(MainWindow.DecideTrayClick(cfg) == MainWindow.TrayClickResult.TogglePeek, "Aod action with trigger TopCentre -> TogglePeek");

        // Aod with trigger TrayIcon -> TogglePeek
        cfg.Aod.Trigger = AodTrigger.TrayIcon;
        Check(MainWindow.DecideTrayClick(cfg) == MainWindow.TrayClickResult.TogglePeek, "Aod action with trigger TrayIcon -> TogglePeek");
    }

    private sealed class DummyMini : IMiniProvider
    {
        public string MiniId { get; }
        public string MiniName => MiniId;
        public string MiniDescription => MiniId;
        public Geometry MiniIcon => AgyPet.Controls.MaterialSymbols.Schedule;
        public bool DefaultEnabled => true;
        public MiniPresentation MiniPresentation => new(true, MiniIcon, "text", Colors.White);
        public event EventHandler? MiniPresentationChanged { add { } remove { } }
        public DummyMini(string id) => MiniId = id;
    }

    private static void TestMiniRegistryOrdered()
    {
        // §11.1 item 4: MiniRegistry.Ordered
        var pA = new DummyMini("mini.a");
        var pB = new DummyMini("mini.b");
        var pC = new DummyMini("mini.c");
        var all = new[] { pA, pB, pC };

        var settings = new AodSettings();
        // Empty order keeps registry order
        var orderedEmpty = MiniRegistry.Ordered(settings, all);
        Check(orderedEmpty.SequenceEqual(all), "Empty order keeps registry order");

        // Partial order puts those first
        settings.Order = new List<string> { "mini.c", "mini.a" };
        var orderedPartial = MiniRegistry.Ordered(settings, all);
        Check(orderedPartial.Select(p => p.MiniId).SequenceEqual(new[] { "mini.c", "mini.a", "mini.b" }), "Partial order puts those first");

        // Unknown ids are ignored
        settings.Order = new List<string> { "unknown.x", "mini.b" };
        var orderedUnknown = MiniRegistry.Ordered(settings, all);
        Check(orderedUnknown.Select(p => p.MiniId).SequenceEqual(new[] { "mini.b", "mini.a", "mini.c" }), "Unknown ids are ignored");

        // Duplicate ids are removed by Normalize
        settings.Order = new List<string> { "mini.b", "mini.a", "mini.b", "", "   " };
        settings.Normalize();
        Check(settings.Order.SequenceEqual(new[] { "mini.b", "mini.a" }), "Normalize removes duplicates and blanks");
        var orderedNormalized = MiniRegistry.Ordered(settings, all);
        Check(orderedNormalized.Select(p => p.MiniId).SequenceEqual(new[] { "mini.b", "mini.a", "mini.c" }), "Ordered handles normalized list");
    }

    private static void TestPodPause()
    {
        // §11.1 item 5: PodPause with a fixed Clock
        var fixedTime = new DateTime(2026, 10, 28, 15, 0, 0);
        PodPause.Clock = () => fixedTime;

        // Resume starts clean
        PodPause.Resume();
        Check(!PodPause.IsPaused, "Resume -> not paused");
        Check(PodPause.Describe() == "", "Resume describe is empty");

        // PauseFor(30 min)
        PodPause.PauseFor(TimeSpan.FromMinutes(30));
        Check(PodPause.IsPaused, "PauseFor -> paused");
        Check(PodPause.Until == fixedTime.AddMinutes(30), "Until is 30 mins later");
        string desc30 = PodPause.Describe();
        Check(desc30.StartsWith("Paused until ") && desc30.Contains("30"), "Describe PauseFor 30m");

        // Not paused once clock passes Until
        fixedTime = fixedTime.AddMinutes(31);
        Check(!PodPause.IsPaused, "Not paused once clock passes Until");
        Check(PodPause.Describe() == "", "Describe empty after Until passed");

        // PauseUntilTomorrow at 23:10
        fixedTime = new DateTime(2026, 10, 28, 23, 10, 0);
        PodPause.PauseUntilTomorrow();
        Check(PodPause.IsPaused, "PauseUntilTomorrow -> paused");
        Check(PodPause.Until == new DateTime(2026, 10, 29, 0, 0, 0), "Until is 00:00 next day");
        Check(PodPause.Describe() == "Paused until tomorrow", "Describe PauseUntilTomorrow");

        // PauseIndefinitely
        PodPause.PauseIndefinitely();
        Check(PodPause.IsPaused, "PauseIndefinitely -> paused");
        Check(PodPause.Until == DateTime.MaxValue, "Until is MaxValue");
        Check(PodPause.Describe() == "Paused", "Describe PauseIndefinitely");

        // Resume
        PodPause.Resume();
        Check(!PodPause.IsPaused, "Resume -> not paused");
        Check(PodPause.Until == null, "Until is null");

        // Reset Clock to system default
        PodPause.Clock = () => DateTime.Now;
    }

    public static double RelativeLuminance(Color c)
    {
        static double Channel(byte val)
        {
            double v = val / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    public static double ContrastRatio(Color c1, Color c2)
    {
        double l1 = RelativeLuminance(c1);
        double l2 = RelativeLuminance(c2);
        double brighter = Math.Max(l1, l2);
        double darker = Math.Min(l1, l2);
        return (brighter + 0.05) / (darker + 0.05);
    }

    private static void TestContrastRatios()
    {
        // §11.1 item 6: Contrast
        foreach (bool dark in new[] { true, false })
        {
            Color main = PodSettingsTheme.GetColor("Ps.Main", dark);
            Color card = PodSettingsTheme.GetColor("Ps.Card", dark);

            string[] textTokens = { "Ps.Text", "Ps.TextSecondary", "Ps.SidebarText", "Ps.TagText" };
            foreach (var tok in textTokens)
            {
                Color textCol = PodSettingsTheme.GetColor(tok, dark);
                double crMain = ContrastRatio(textCol, main);
                double crCard = ContrastRatio(textCol, card);
                Check(crMain >= 4.5, $"{tok} vs Ps.Main ({dark}) >= 4.5: {crMain:F2}");
                Check(crCard >= 4.5, $"{tok} vs Ps.Card ({dark}) >= 4.5: {crCard:F2}");
            }
        }

        // Every ModColors entry with black is >= 7
        Color[] modColors =
        {
            ModColors.Calendar,
            ModColors.Music,
            ModColors.Pomodoro,
            ModColors.Screenshots,
            ModColors.Downloads,
            ModColors.Files,
            ModColors.SystemMod,
            ModColors.Weather,
            ModColors.Antigravity
        };

        foreach (var mc in modColors)
        {
            double cr = ContrastRatio(mc, Colors.Black);
            Check(cr >= 7.0, $"ModColor {mc} vs Black >= 7.0: {cr:F2}");
        }
    
        // The whole pod palette, and the flat colour of every Antigravity state.
        foreach (var (name, color) in AgyPet.Controls.PodPalette.All)
        {
            double cr = ContrastRatio(color, Colors.Black);
            Check(cr >= 7.0, $"PodPalette.{name} vs Black >= 7.0: {cr:F2}");
        }
        foreach (AgyPet.Models.PetState state in Enum.GetValues<AgyPet.Models.PetState>())
        {
            var c = AgyPet.Controls.PodVisualSpec.GetCardColor(state);
            Check(AgyPet.Controls.PodPalette.All.Any(t => t.Color == c), $"Antigravity {state} uses a palette colour");
        }
    }

    private static void TestSettingsSearchIndex()
    {
        // §11.1 item 7: SettingsSearchIndex
        var validPageIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "overview", "aod", "pod", "edgelight", "festive", "calendar", "music", "pomodoro",
            "files", "dictation", "system", "weather",
            "antigravity", "privacy", "about"
        };

        // 1. Every pageId is valid
        foreach (var entry in SettingsSearchIndex.Entries)
        {
            Check(validPageIds.Contains(entry.PageId), $"Search index pageId '{entry.PageId}' is valid");
            Check(!string.IsNullOrWhiteSpace(entry.Text), $"Search index text for '{entry.PageId}' is not empty");
        }

        // 2. Build each page and verify every anchor exists on its page
        var pageMap = new Dictionary<string, SettingsPage>(StringComparer.OrdinalIgnoreCase)
        {
            ["overview"] = new AgyPet.Views.PodSettings.Pages.OverviewPage(_ => { }),
            ["aod"] = new AgyPet.Views.PodSettings.Pages.AodPage(_ => { }),
            ["pod"] = new AgyPet.Views.PodSettings.Pages.PodTrayPage(_ => { }),
            ["edgelight"] = new AgyPet.Views.PodSettings.Pages.EdgeLightPage(),
            ["festive"] = new AgyPet.Views.PodSettings.Pages.FestivePage(),
            ["calendar"] = new AgyPet.Views.PodSettings.Pages.CalendarPage((_, _) => { }),
            ["music"] = new AgyPet.Views.PodSettings.Pages.MusicPage(_ => { }),
            ["pomodoro"] = new AgyPet.Views.PodSettings.Pages.PomodoroPage(_ => { }),
            ["files"] = new AgyPet.Views.PodSettings.Pages.FilesPage(),
            ["dictation"] = new AgyPet.Views.PodSettings.Pages.DictationPage(),
            ["system"] = new AgyPet.Views.PodSettings.Pages.SystemPage(),
            ["weather"] = new AgyPet.Views.PodSettings.Pages.WeatherPage(_ => { }),
            ["antigravity"] = new AgyPet.Views.PodSettings.Pages.AntigravityPage(_ => { }),
            ["privacy"] = new AgyPet.Views.PodSettings.Pages.PrivacyPage(_ => { }),
            ["about"] = new AgyPet.Views.PodSettings.Pages.AboutPage(_ => { })
        };

        foreach (var entry in SettingsSearchIndex.Entries)
        {
            if (string.IsNullOrEmpty(entry.Anchor)) continue;
            var page = pageMap[entry.PageId];
            var found = FindElementByTag(page.Content as DependencyObject, entry.Anchor);
            Check(found != null, $"Anchor '{entry.Anchor}' exists on page '{entry.PageId}'");
        }

        // Clean up
        foreach (var page in pageMap.Values)
        {
            page.Dispose();
        }
    }

    private static FrameworkElement? FindElementByTag(DependencyObject? root, string tag)
    {
        if (root == null) return null;
        if (root is FrameworkElement fe && string.Equals(fe.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
        {
            return fe;
        }

        if (root is Panel panel)
        {
            foreach (UIElement child in panel.Children)
            {
                var found = FindElementByTag(child, tag);
                if (found != null) return found;
            }
        }
        else if (root is ContentControl cc && cc.Content is DependencyObject cdo)
        {
            var found = FindElementByTag(cdo, tag);
            if (found != null) return found;
        }
        else if (root is Border b && b.Child != null)
        {
            var found = FindElementByTag(b.Child, tag);
            if (found != null) return found;
        }

        return null;
    }
}
