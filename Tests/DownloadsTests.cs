using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.Modules.Downloads;
using AgyPet.Native;

static class DownloadsTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception("Downloads: " + message); }
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
    public static void Run()
    {
        Rules(); Tracker(); Probe(); Module(); RecentMini(); RunDispatcher(Watcher);
        Console.WriteLine("Downloads: temp rules, sanitising, formatting, tracker transitions, probe limits, exclusive-write probing, module lifecycle/privacy/toasts and real folder watcher tests passed.");
    }
    private static void Rules()
    {
        foreach (string suffix in new[] { ".CRDOWNLOAD", ".part", ".opdownload" })
        { Check(TempFileRules.TryParse("photo.jpg" + suffix, out var file) && file.FinalPath == "photo.jpg", "suffix and final name"); }
        Check(TempFileRules.TryParse("Unconfirmed 123.crdownload", out var unconfirmed) && unconfirmed.DisplayName == "Download", "unconfirmed name");
        Check(!TempFileRules.TryParse("video.part-Frag12", out _) && !TempFileRules.TryParse("video.ytdl", out _), "ignore fragments/metadata");
        Check(TempFileRules.Sanitize("invoice\u202efdp\u2066\u200b.exe") == "invoicefdp.exe", "strip bidi and zero-width formatting");
        Check(TempFileRules.Sanitize("  some   file.zip  ") == "some file.zip", "collapse whitespace");
        Check(TempFileRules.Sanitize(new string('x', 300) + ".exe").EndsWith(".exe"), "capping retains extension");
        Check(TempFileRules.FormatBytes(1010L * 1024 * 1024) == "0.99 GB", "promote before four digits");
        Check(TempFileRules.FormatBytes(999.6 * 1024 * 1024) == "0.98 GB", "rounding does not produce a wide 1000 MB label");
        Check(TempFileRules.FormatBytes(142L * 1024 * 1024) == "142 MB", "size formatting");
        Check(TempFileRules.FormatBytes(8.3 * 1024 * 1024, true) == "8.3 MB/s", "speed formatting");
        Check(TempFileRules.IsDirectChild(@"C:\Downloads", @"C:\Downloads\file.zip") && !TempFileRules.IsDirectChild(@"C:\Downloads", @"C:\Downloads\..\escape.exe"), "path containment");

        Check(TempFileRules.FormatDuration(S(0.4)) == "1 sec", "duration < 1s");
        Check(TempFileRules.FormatDuration(S(12)) == "12 sec", "duration 12s");
        Check(TempFileRules.FormatDuration(S(59)) == "59 sec", "duration 59s");
        Check(TempFileRules.FormatDuration(S(60)) == "1 min", "duration 60s");
        Check(TempFileRules.FormatDuration(S(3599)) == "59 min", "duration 3599s");
        Check(TempFileRules.FormatDuration(S(3600)) == "1 h", "duration 3600s");
        Check(TempFileRules.FormatDuration(S(3725)) == "1 h 2 min", "duration 3725s");

        Check(TempFileRules.FormatAge(S(59)) == "Just now", "age 59s");
        Check(TempFileRules.FormatAge(S(60)) == "1 min ago", "age 60s");
        Check(TempFileRules.FormatAge(S(59 * 60)) == "59 min ago", "age 59 min");
        Check(TempFileRules.FormatAge(S(60 * 60)) == "1 hour ago", "age 1 hour");
        Check(TempFileRules.FormatAge(S(23 * 3600)) == "23 hours ago", "age 23 hours");
        Check(TempFileRules.FormatAge(S(24 * 3600)) == "1 day ago", "age 24 hours");
    }
    private static void Tracker()
    {
        var tracker = new DownloadTracker();
        Check(tracker.NextTick(S(0)) == null, "no idle timer");
        tracker.Appeared("x.part", 100, S(0));
        Check(tracker.Snapshot(S(0)).Form == DownloadForm.Hidden, "pending hidden");
        tracker.Sample("x.part", 200, S(1));
        Check(tracker.Snapshot(S(1)).Form == DownloadForm.Active && tracker.ActivityStep == 1, "growth activates after one second");
        tracker.Sample("x.part", 250, S(1.5)); Check(tracker.ActivityStep == 1, "extra inputs cannot advance the ring twice in a second");
        tracker.Sample("x.part", 300, S(2));
        Check(tracker.Snapshot(S(2)).Speed == 100, "speed from sample window");
        tracker.Renamed("x.part", "named.zip.part", S(2));
        string id = tracker.Snapshot(S(2)).Rows[0].Id;
        Check(tracker.Snapshot(S(2)).Rows[0].DisplayName == "named.zip" && tracker.Snapshot(S(2)).Speed == 100, "temp rename keeps samples");
        tracker.Sample("named.zip.part", 300, S(12));
        Check(tracker.Snapshot(S(12)).Form == DownloadForm.Paused && tracker.ActivityStep == 2, "pause without ring advance");
        tracker.Sample("named.zip.part", 300, S(612));
        Check(tracker.Snapshot(S(612)).Form == DownloadForm.Hidden && tracker.NextTick(S(612)) == S(642), "dormant hidden, slow timer");
        tracker.Wake("named.zip.part"); tracker.Sample("named.zip.part", 400, S(613));
        Check(tracker.Snapshot(S(613)).Form == DownloadForm.Active && tracker.Snapshot(S(613)).Speed == 0, "resume resets speed window");
        tracker.Renamed("named.zip.part", "named.zip", S(614));
        var completedRow = tracker.DrainCompletions().Single();
        Check(tracker.Snapshot(S(614)).Form == DownloadForm.Finished && completedRow.Id == id, "completion event once");
        Check(completedRow.Duration == S(614), "duration tracks appearance to completion");
        tracker.SetHeld(true, S(615));
        Check(tracker.Snapshot(S(630)).Rows[0].Duration == S(614), "hover does not alter computed duration");
        tracker.SetHeld(false, S(630));
        Check(tracker.Snapshot(S(632)).Form == DownloadForm.Finished && tracker.Snapshot(S(633)).Form == DownloadForm.Hidden, "remaining flash resumes after hover");
        tracker.Clear(); tracker.Appeared("old.crdownload", 99, S(0), true); tracker.Sample("old.crdownload", 99, S(10));
        Check(tracker.Snapshot(S(10)).Rows.Count == 0 && tracker.NextTick(S(10)) == S(40), "orphan never shown");
        tracker.Removed("old.crdownload", S(11), false); Check(tracker.NextTick(S(11)) == null, "cancellation drops silently");
        tracker.Appeared("tiny.part", 0, S(12)); tracker.Removed("tiny.part", S(12.1), true);
        Check(tracker.Snapshot(S(12.1)).Form == DownloadForm.Finished, "tiny completion skips active");
        tracker.Appeared("scan.part", 0, S(12.15), fromScan: true);
        tracker.Renamed("scan.part", "scan.zip", S(12.18));
        Check(tracker.DrainCompletions().Last().Duration == null, "scan-found download has null duration");
        tracker.Reconcile(Array.Empty<(string, long?)>(), S(12.2), _ => true);
        Check(tracker.DrainCompletions().Count == 0, "rescan cannot duplicate completion");
        tracker.Clear(); tracker.Appeared("early.part", 0, S(0)); tracker.Sample("early.part", 100, S(.5)); tracker.Sample("early.part", 100, S(1));
        Check(tracker.Snapshot(S(1)).Form == DownloadForm.Active, "growth before one second is retained");
        tracker.Clear(); for (int i = 0; i < 200; i++) tracker.Appeared($"{i}.part", 0, S(0));
        Check(tracker.ProbePaths(S(1)).Count == 64, "64 probes maximum per tick");
        foreach (string path in tracker.ProbePaths(S(1))) tracker.Sample(path, 100, S(1));
        Check(tracker.ActivityStep == 1, "aggregate growth advances ring once per tick");
    }
    private static void Probe()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pod-downloads-probe-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "exclusive.part");
            using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                writer.SetLength(1234); writer.Flush(); Check(FileSizeProbe.Read(path) == 1234, "probe reads an exclusively opened browser file");
                writer.SetLength(5678); writer.Flush(); Check(FileSizeProbe.Read(path) == 5678, "probe observes new length");
            }
            for (int i = 0; i < 20; i++)
            { Check(FileSizeProbe.Read(path) == 5678, "probe closes handle"); string renamed = path + ".rename"; File.Move(path, renamed); File.Move(renamed, path); }
            string alternate = path + ".race";
            var renames = Task.Run(() => { for (int i = 0; i < 200; i++) { File.Move(path, alternate); File.Move(alternate, path); } });
            while (!renames.IsCompleted) { FileSizeProbe.Read(path); FileSizeProbe.Read(alternate); }
            renames.GetAwaiter().GetResult();
            Check(FileSizeProbe.Read(path) == 5678, "concurrent renames are never blocked by probes");
            string deep = Path.Combine(dir, new string('a', 90), new string('b', 90), new string('c', 50)); Directory.CreateDirectory(deep);
            string longPath = Path.Combine(deep, "long.part"); File.WriteAllBytes(longPath, new byte[16]);
            Check(longPath.Length > 260 && FileSizeProbe.Read(longPath) == 16, "long path probing");
        }
        finally { RemoveFixture(dir); }
    }
    private static void Module()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pod-downloads-fake"); string temp = Path.Combine(folder, "file.zip.part"); string final = Path.Combine(folder, "file.zip");
        var sizes = new System.Collections.Generic.Dictionary<string, long>();
        var revealed = new System.Collections.Generic.List<string>(); var opened = new System.Collections.Generic.List<string>();
        var toasts = new System.Collections.Generic.List<(string Key, string Body)>(); TimeSpan now = S(0); int probes = 0;
        var settings = SettingsService.Instance; settings.DownloadsEnabled = true;
        settings.UpdateDownloads(d => { d.ShowFinished = true; d.NotificationsEnabled = true; });
        var module = new DownloadsModule(new DownloadsServices { Clock = () => now, ResolveFolder = () => folder,
            ProbeSize = p => { probes++; return sizes.TryGetValue(p, out long n) ? n : null; }, FileExists = sizes.ContainsKey, FolderExists = _ => true,
            Enumerate = _ => sizes.Keys.ToArray(), Reveal = revealed.Add, OpenFolder = opened.Add,
            ShowToast = (key, title, body, actions, expires) => toasts.Add((key, body)), RemoveToast = _ => { },
            UseSystemEvents = false, UseWatcher = false, UseToastRouting = false });
        try
        {
            module.Start(); Check(module.Presentation.Visibility == CardVisibility.Hidden && !module.IsTimerRunning, "module idle and no timer");
            sizes[temp] = 0; module.ProcessChange(new(FolderChangeKind.Appeared, temp));
            now = S(1); sizes[temp] = 4096; module.Evaluate(); string key = module.Presentation.ContentKey;
            string second = Path.Combine(folder, "second.zip.part"); sizes[second] = 0; now = S(1.2);
            int beforeEvent = probes; module.ProcessChange(new(FolderChangeKind.Appeared, second));
            Check(probes == beforeEvent + 1, "filename event probes only its own file, not the active catalogue");
            sizes.Remove(second); module.ProcessChange(new(FolderChangeKind.Removed, second));
            now = S(2); sizes[temp] = 8192; module.Evaluate(); Check(module.Presentation.ContentKey == key, "bytes and speed excluded from ContentKey");
            module.SetHovered(true); Check(module.Presentation.Visibility == CardVisibility.Expanded, "hover expands"); module.SetHovered(false);
            int changed = 0; module.PresentationChanged += (_, _) => changed++;
            settings.PrivacyMode = true; Check(changed > 0, "shared privacy refresh");
            Check(module.Presentation.CardColor == DownloadsModule.DownloadingSurface, "white active surface");
            sizes.Remove(temp); sizes[final] = 8192; module.ProcessChange(new(FolderChangeKind.Renamed, final, temp));
            Check(module.Presentation.CardColor == DownloadsModule.FinishedSurface && module.Landed?.From == DownloadsModule.DownloadingSurface, "chartreuse, sweeping over the white");
            now = S(4); module.Evaluate(); Check(toasts.Count == 1 && toasts[0].Body == "A download finished", "private toast after batching window");
            module.HandleToastAction("show", toasts[0].Key); Check(revealed.Single() == final, "opaque toast key resolves valid path");
            module.HandleToastAction("show", "unknown"); Check(opened.Count == 1, "unknown toast key opens folder only");
            module.ProcessChange(new(FolderChangeKind.Appeared, Path.Combine(folder, "..", "escape.part"))); Check(module.Snapshot.Rows.Count == 1, "reject outside folder");
            settings.DownloadsEnabled = false; Check(module.Presentation.Visibility == CardVisibility.Hidden && !module.IsTimerRunning, "disable clears and stops");
            settings.DownloadsEnabled = true; sizes.Clear(); module.RetryFolder(); Check(!module.IsTimerRunning, "empty rescan stops timer");
            sizes[temp] = 100; sizes[final] = 0; module.ProcessChange(new(FolderChangeKind.Appeared, temp));
            sizes.Remove(temp); module.ProcessChange(new(FolderChangeKind.Removed, temp));
            Check(module.Snapshot.Form == DownloadForm.Hidden && !module.IsTimerRunning, "Firefox/Zen placeholder is not a cancelled download completion");
            settings.UpdateDownloads(d => d.ShowFinished = false); settings.ResetToDefaults(); Check(!settings.Downloads.ShowFinished, "reset preserves downloads settings");
            int beforeHiddenCompletion = changed;
            sizes[temp] = 10; module.ProcessChange(new(FolderChangeKind.Appeared, temp));
            sizes.Remove(temp); sizes[final] = 10; module.ProcessChange(new(FolderChangeKind.Renamed, final, temp));
            Check(module.Presentation.Visibility == CardVisibility.Hidden && changed > beforeHiddenCompletion,
                "drawer data refreshes after a completion even when the finished flash is disabled");
        }
        finally { module.Stop(); settings.DownloadsEnabled = false; settings.PrivacyMode = false; }
    }
    private static void RecentMini()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pod-downloads-recent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var revealed = new System.Collections.Generic.List<string>();
            var module = new DownloadsModule(new DownloadsServices
            {
                ResolveFolder = () => folder,
                UseSystemEvents = false,
                UseToastRouting = false,
                OpenFolder = _ => { },
                Reveal = revealed.Add,
                ShowToast = (_, _, _, _, _) => { },
                RemoveToast = _ => { }
            });
            var mini = (RecentDownloadsMini)module.Minis.Single();
            Check(mini.MiniId == "downloads.recent", "mini id");
            Check(mini.IsExpandable, "recent downloads mini is expandable");
            Check(mini.MiniPresentation.Surface == DownloadsModule.FinishedSurface, "chartreuse surface");

            File.WriteAllBytes(Path.Combine(folder, "partial.crdownload"), new byte[100]);
            File.WriteAllBytes(Path.Combine(folder, "zero.pdf"), Array.Empty<byte>());
            string f1 = Path.Combine(folder, "doc1.pdf"); File.WriteAllBytes(f1, new byte[1024]);
            File.SetCreationTimeUtc(f1, DateTime.UtcNow.AddMinutes(-10));
            string f2 = Path.Combine(folder, "doc2.zip"); File.WriteAllBytes(f2, new byte[2048]);
            File.SetCreationTimeUtc(f2, DateTime.UtcNow.AddMinutes(-5));
            string f3 = Path.Combine(folder, "doc3.exe"); File.WriteAllBytes(f3, new byte[4096]);
            File.SetCreationTimeUtc(f3, DateTime.UtcNow.AddMinutes(-1));

            var items = module.GetRecentDownloads();
            Check(items.Count == 3, "3 recent items returned");
            Check(items[0].DisplayName == "doc3.exe" && items[1].DisplayName == "doc2.zip" && items[2].DisplayName == "doc1.pdf", "newest 3 completed files");
            Check(!items.Any(i => i.DisplayName.Contains("partial") || i.DisplayName.Contains("zero")), "temp and zero-byte files excluded");

            var view = (AgyPet.Controls.RecentDownloadsExpandedView)mini.CreateExpandedView()!;
            var row = view.Rows.First();
            row.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(revealed.Single() == f3, "row click calls Reveal, never opens or executes");
        }
        finally
        {
            RemoveFixture(folder);
        }
    }
    private static void RunDispatcher(Func<Task> body)
    {
        var dispatcher = Dispatcher.CurrentDispatcher; var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var frame = new DispatcherFrame(); Exception? error = null;
        dispatcher.BeginInvoke(async () => { try { await body(); } catch (Exception ex) { error = ex; } finally { frame.Continue = false; } });
        Dispatcher.PushFrame(frame); SynchronizationContext.SetSynchronizationContext(previous);
        if (error != null) throw error;
    }
    private static async Task Watcher()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pod-downloads-watch-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        var module = new DownloadsModule(new DownloadsServices { ResolveFolder = () => folder, UseSystemEvents = false, UseToastRouting = false,
            OpenFolder = _ => { }, Reveal = _ => { }, ShowToast = (_, _, _, _, _) => { }, RemoveToast = _ => { } });
        SettingsService.Instance.DownloadsEnabled = true;
        SettingsService.Instance.UpdateDownloads(d => { d.ShowFinished = true; d.NotificationsEnabled = false; });
        async Task Wait(Func<bool> predicate)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!predicate()) { if (watch.Elapsed.TotalSeconds > 5) throw new Exception("Downloads watcher timeout"); await Task.Delay(30); }
        }
        try
        {
            module.Start(); string temp = Path.Combine(folder, "real.zip.part"), final = Path.Combine(folder, "real.zip");
            File.WriteAllBytes(temp, new byte[100]); await Task.Delay(100); File.Move(temp, final);
            await Wait(() => module.Snapshot.Form == DownloadForm.Finished);
            Check(module.Snapshot.Rows.Single().FinalPath == final, "real watcher rename completion");
            module.OnCardClicked(); Check(module.Snapshot.Form == DownloadForm.Hidden, "finished click dismisses flash");
            module.ProcessChange(new(FolderChangeKind.Error)); await Task.Delay(650);
            Check(!module.IsTimerRunning, "overflow rescan reconciles and returns to idle");
            string cancelled = Path.Combine(folder, "cancel.part"); File.WriteAllBytes(cancelled, new byte[100]); await Task.Delay(100); File.Delete(cancelled);
            await Task.Delay(150); Check(module.Snapshot.Form == DownloadForm.Hidden && !module.IsTimerRunning, "real cancellation drops");
        }
        finally { module.Stop(); SettingsService.Instance.DownloadsEnabled = false; RemoveFixture(folder); }
    }
    private static void RemoveFixture(string directory)
    {
        string target = Path.GetFullPath(directory);
        if (!string.Equals(Path.GetDirectoryName(target), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), StringComparison.OrdinalIgnoreCase)
            || !Path.GetFileName(target).StartsWith("pod-downloads-", StringComparison.Ordinal))
            throw new InvalidOperationException("Refusing to remove a directory outside the Downloads test fixture root.");
        Directory.Delete(target, true);
    }
}
