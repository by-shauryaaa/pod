using System;
using System.IO;
using System.Linq;
using AgyPet.Config;
using AgyPet.Views.Setup;

// First run (docs/v1-checklist.md → First-run experience): the pod says hello, then the setup window opens.
static partial class Program
{
    static void RunFirstRunTests()
    {
        var oldPath = PetConfig.PathOverride;
        string dir = Path.Combine(Path.GetTempPath(), $"agpod-firstrun-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            PetConfig.PathOverride = Path.Combine(dir, "missing.json");
            Check(PetConfig.Load().SetupVersion == 0, "First run: a new install hasn't done setup");

            string existing = Path.Combine(dir, "existing.json");
            File.WriteAllText(existing, "{\"EnableAntigravity\": true}");
            PetConfig.PathOverride = existing;
            Check(PetConfig.Load().SetupVersion == AppConfigData.CurrentSetupVersion, "First run: someone already using pod skips setup");
            Check(File.ReadAllText(existing).Contains("\"SetupVersion\""), "First run: that's saved, so it's decided once");

            string fresh = Path.Combine(dir, "fresh.json");
            PetConfig.PathOverride = fresh;
            PetConfig.Save(new AppConfigData());
            Check(PetConfig.Load().SetupVersion == 0, "First run: a config saved before setup (the installer's) still shows setup");
        }
        finally
        {
            PetConfig.PathOverride = oldPath;
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
        Console.WriteLine("First run: setup flag and migration tests passed.");
        RunAntigravityOptionalTests();
    }

    // Antigravity is optional: detected, never forced on, and its switch owns the hooks.
    static void RunAntigravityOptionalTests()
    {
        var oldHome = AgyPet.Utils.AntigravityProbe.HomeOverride;
        var oldLocal = AgyPet.Utils.AntigravityProbe.LocalAppDataOverride;
        var oldPath = PetConfig.PathOverride;
        string home = Path.Combine(Path.GetTempPath(), $"agpod-ag-{Guid.NewGuid():N}");
        Directory.CreateDirectory(home);
        try
        {
            AgyPet.Utils.AntigravityProbe.HomeOverride = home;
            AgyPet.Utils.AntigravityProbe.LocalAppDataOverride = home;
            string gemini = Path.Combine(home, ".gemini");

            Check(!AgyPet.Utils.AntigravityProbe.IsInstalled(), "Antigravity: not detected on a clean PC");
            var (ok, msg) = AgyPet.Install.HookInstaller.Install();
            Check(!ok && msg == AgyPet.Install.HookInstaller.NotInstalledMessage, "Antigravity: hooks refuse to install without it");
            Check(!Directory.Exists(gemini), "Antigravity: ~/.gemini is never created for people without it");

            Directory.CreateDirectory(Path.Combine(gemini, "config"));
            Check(!AgyPet.Utils.AntigravityProbe.IsInstalled(), "Antigravity: Gemini CLI's ~/.gemini alone doesn't count");
            Directory.CreateDirectory(Path.Combine(gemini, "antigravity"));
            Check(AgyPet.Utils.AntigravityProbe.IsInstalled(), "Antigravity: detected from its data folder");
            Directory.Delete(Path.Combine(gemini, "antigravity"));
            string exe = Path.Combine(home, "Programs", "Antigravity", "Antigravity.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
            File.WriteAllText(exe, "");
            Check(AgyPet.Utils.AntigravityProbe.IsInstalled(), "Antigravity: detected from its app");

            var D = AgyPet.Install.HookSync.Decide;
            Check(D(true, true, false) == AgyPet.Install.HookSync.Change.Install, "Antigravity: on + installed adds the hooks");
            Check(D(true, false, false) == AgyPet.Install.HookSync.Change.None, "Antigravity: on without Antigravity adds nothing");
            Check(D(false, true, true) == AgyPet.Install.HookSync.Change.Uninstall, "Antigravity: off removes the hooks");
            Check(D(false, false, true) == AgyPet.Install.HookSync.Change.Uninstall, "Antigravity: off removes the hooks even after Antigravity is gone");
            Check(D(true, true, true) == AgyPet.Install.HookSync.Change.None && D(false, true, false) == AgyPet.Install.HookSync.Change.None,
                "Antigravity: nothing to do when the hooks already match");

            // Switching off removes only agPod's entry and keeps everything else in hooks.json.
            string hooks = Path.Combine(gemini, "config", "hooks.json");
            File.WriteAllText(hooks, "{\"pet\": {\"Stop\": []}, \"other\": {\"Stop\": []}}");
            Check(AgyPet.Install.HookInstaller.IsInstalled(), "Antigravity: test hooks are in place");
            var (offOk, _) = AgyPet.Install.HookSync.Apply(enabled: false);
            string after = File.ReadAllText(hooks);
            Check(offOk && !AgyPet.Install.HookInstaller.IsInstalled() && after.Contains("\"other\""), "Antigravity: switching off removes only pod's hooks");

            // Someone already using agPod keeps Antigravity as it was.
            string cfg = Path.Combine(home, "existing.json");
            File.WriteAllText(cfg, "{\"EnableAntigravity\": true}");
            PetConfig.PathOverride = cfg;
            var data = PetConfig.Load();
            Check(data.EnableAntigravity, "Antigravity: existing users' settings are untouched");

            // New installs: setup turns Antigravity on only when it's here.
            PetConfig.PathOverride = Path.Combine(home, "new.json");
            SettingsService.Instance.Reload();
            AgyPet.Views.Setup.SetupWindow.ApplyDefaults();
            Check(SettingsService.Instance.EnableAntigravity, "Antigravity: setup turns it on when it's installed");
            File.Delete(exe);
            AgyPet.Views.Setup.SetupWindow.ApplyDefaults();
            Check(!SettingsService.Instance.EnableAntigravity, "Antigravity: setup leaves it off when it isn't");
        }
        finally
        {
            AgyPet.Utils.AntigravityProbe.HomeOverride = oldHome;
            AgyPet.Utils.AntigravityProbe.LocalAppDataOverride = oldLocal;
            PetConfig.PathOverride = oldPath;
            SettingsService.Instance.Reload();
            try { Directory.Delete(home, true); } catch (IOException) { }
        }
        Console.WriteLine("Antigravity optional: detection, defaults and hook switch tests passed.");
    }

    // --ui-firstrun: the real pod greets, the setup window opens with the default mods on, and closing it finishes setup.
    static void RunUiFirstRunTest(string[] args)
    {
        var app = CreateTestApp();
        // A PC without Antigravity, so nothing here reaches the real ~/.gemini.
        string fakeHome = Path.Combine(Path.GetTempPath(), $"agpod-home-{Guid.NewGuid():N}");
        Directory.CreateDirectory(fakeHome);
        AgyPet.Utils.AntigravityProbe.HomeOverride = AgyPet.Utils.AntigravityProbe.LocalAppDataOverride = fakeHome;
        var settings = SettingsService.Instance;
        settings.Reload();
        settings.SetupDone = false;
        settings.MusicEnabled = settings.DownloadsEnabled = settings.ScreenshotsEnabled = false;
        settings.AodEnabled = false;

        var window = CreateQuietPod();
        var welcome = window.Welcome!;
        var seen = new System.Collections.Generic.List<string>();
        int phase = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            try
            {
                double t = clock.Elapsed.TotalSeconds;
                if (welcome.CurrentText is { } text && !seen.Contains(text)) seen.Add(text);
                switch (phase)
                {
                    case 0 when t > .5:
                        window.StartFirstRun();
                        Check(welcome.IsGreeting && welcome.CurrentText == "hi.", "the pod says hi.");
                        Check(welcome.Presentation.Visibility == AgyPet.Modules.CardVisibility.Normal, "as a card in the pod");
                        Check(settings.MusicEnabled && settings.DownloadsEnabled && settings.ScreenshotsEnabled, "Music, Downloads and Screenshots start on");
                        Check(settings.AodEnabled && settings.Aod.Trigger == AodTrigger.TopCentre, "the always-on display starts on, when you touch the top");
                        Check(!settings.EnableAntigravity, "Antigravity starts off on a PC without it");
                        Check(!settings.DictationEnabled, "Dictation waits to be switched on: it needs a download and takes over Caps Lock");
                        Check(!new AgyPet.State.PodLauncherController().Let(c => { c.Refresh(AgyPet.Modules.ModuleRegistry.Modules); return c.EnabledModules.Contains(welcome); }),
                            "the hello isn't a mod in the drawer");
                        if (args.Contains("--shots")) SaveVisual(window, "firstrun-hi.png");
                        phase = 1; clock.Restart(); break;
                    case 1 when t > 1.8:
                        Check(welcome.CurrentText == "i'm pod.", $"then says i'm pod. ({welcome.CurrentText})");
                        if (args.Contains("--shots")) SaveVisual(window, "firstrun-name.png");
                        phase = 2; clock.Restart(); break;
                    case 2 when t > 3.2:
                        Check(!welcome.IsGreeting && welcome.Presentation.Visibility == AgyPet.Modules.CardVisibility.Hidden, "and steps aside");
                        Check(seen.SequenceEqual(new[] { "hi.", "i'm pod." }), "in that order");
                        var setup = window.Setup;
                        Check(setup != null && setup.IsVisible && setup.Step == 0, "the setup window opens on its first page");
                        bool offersDictation = false;
                        for (int i = 0; i < setup!.StepCount; i++)
                        {
                            setup.Go(i);
                            setup.UpdateLayout();
                            offersDictation |= DictationTests.Below<System.Windows.Controls.TextBlock>(setup).Any(t => t.Text == "Dictation");
                            if (args.Contains("--shots")) SaveVisual(setup, $"firstrun-setup-{i}.png");
                        }
                        Check(setup.Step == setup.StepCount - 1, "every page opens");
                        Check(offersDictation, "Dictation is among the mods to pick, without Developer mode");
                        Check(!settings.SetupDone, "setup isn't done while the window is open");
                        setup.Close();
                        phase = 3; clock.Restart(); break;
                    case 3 when t > .3:
                        Check(settings.SetupDone, "closing the window finishes setup");
                        Check(window.Setup == null, "and it's gone");
                        Console.WriteLine("--ui-firstrun passed.");
                        timer.Stop(); window.Close(); app.Shutdown(); break;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAILED: " + ex.Message);
                timer.Stop(); window.Setup?.Close(); window.Close(); app.Shutdown(1);
            }
        };
        timer.Start();
        window.Show();
        app.Run();
    }

    static TResult Let<T, TResult>(this T value, Func<T, TResult> f) => f(value);
}
