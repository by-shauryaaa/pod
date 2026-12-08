using AgyPet.Controls;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AgyPet.Native;
using AgyPet.State;
using AgyPet.Models;

static partial class Program
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static IReadOnlyList<NativeApproval> Parse(string json, bool supported = true)
    {
        using var doc = JsonDocument.Parse(json);
        return NativeApproval.Parse(doc.RootElement, "server", 123, "conversation", "trajectory", @"C:\repo", supported);
    }

    [STAThread]
    static void Main(string[] args)
    {
        // Tests use a throwaway config; only the live Antigravity probes use the real one.
        bool live = args.Contains("--ui-probe") || args.Contains("--live") || args.Contains("--deny-probe");
        string? tempConfig = live ? null : Path.Combine(Path.GetTempPath(), $"agpod-test-config-{Guid.NewGuid():N}.json");
        AgyPet.Config.PetConfig.PathOverride = tempConfig;
        try
        {
            RunMode(args);
        }
        finally
        {
            if (tempConfig != null && File.Exists(tempConfig)) File.Delete(tempConfig);
        }
    }

    static void RunMode(string[] args)
    {
        if (args.Contains("--ui-probe")) { RunUiProbe(); return; }
        if (args.Contains("--ui-style")) { RunUiStylePreview(); return; }
        if (args.Contains("--settings-memory")) { RunSettingsMemoryTest(); return; }
        if (args.Contains("--ui-host")) { RunUiHostTest(); return; }
        if (args.Contains("--ui-calendar")) { RunUiCalendarTest(); return; }
        if (args.Contains("--ui-calendar-mini")) { RunUiCalendarMiniTest(); return; }
        if (args.Contains("--ui-calendar-overlap")) { RunUiCalendarOverlapTest(); return; }
        if (args.Contains("--ui-pomodoro-fullscreen")) { RunUiPomodoroFullscreenTest(); return; }
        if (args.Contains("--ui-pomodoro")) { RunUiPomodoroTest(); return; }
        if (args.Contains("--ui-downloads")) { RunUiDownloadsTest(); return; }
        if (args.Contains("--ui-music")) { RunUiMusicTest(); return; }
        if (args.Contains("--ui-screenshots")) { RunUiScreenshotsTest(); return; }
        if (args.Contains("--music-resource")) { RunMusicResourceCheck(args); return; }
        if (args.Contains("--music-cost")) { RunMusicCostProbe(); return; }
        if (args.Contains("--mesh-cost")) { RunMeshCostProbe(); return; }
        if (args.Contains("--ui-launcher")) { RunUiLauncherTest(); return; }
        if (args.Contains("--music-probe")) { MusicTests.Probe(args); return; }
        if (args.Contains("--scrobble-probe")) { ScrobblerTests.Probe(args); return; }
        if (args.Contains("--ui-scrobbler")) { RunUiScrobblerTest(); return; }
        if (args.Contains("--ui-captiveportal")) { RunUiCaptivePortalTest(); return; }
        if (args.Contains("--ui-aod")) { RunUiAodTest(); return; }
        if (args.Contains("--ui-snow")) { RunUiSnowTest(args); return; }
        if (args.Contains("--render-festive")) { RenderFestiveStills(args[Array.IndexOf(args, "--render-festive") + 1]); return; }
        if (args.Contains("--ui-festive")) { RunUiFestiveTest(args); return; }
        if (args.Contains("--render-snow")) { RenderSnowStills(args[Array.IndexOf(args, "--render-snow") + 1]); return; }
        if (args.Contains("--ui-edgelight")) { RunUiEdgeLightTest(args); return; }
        if (args.Contains("--ui-settings2")) { CreateTestApp(); AgyPet.Tests.PodSettingsUiTests.Run(); return; }
        if (args.Contains("--settings-preview")) { RunSettingsPreview(); return; }
        if (args.Contains("--native-probe")) { RunNativeProbe().GetAwaiter().GetResult(); return; }
        if (args.Contains("--generate-icon")) { GenerateAppIcon("Assets/app.ico"); return; }
        RunAsync(args).GetAwaiter().GetResult();
        LauncherControllerTests();
        MeshGradientTests();
        CaptivePortalTests.Run();
        CalendarTests.Run();
        PomodoroTests.Run();
        DownloadsTests.Run();
        ScreenshotsTests.Run();
        MusicTests.Run();
        ScrobblerTests.Run();
        AodTests.Run();
        SnowTests.Run();
        FestiveTests.Run();
        EdgeLightTests.Run();
        AgyPet.Tests.PodSettingsTests.Run();
        AgyPet.Tests.NativeDiscoveryTests.RunAsync(Check).GetAwaiter().GetResult();
        AgyPet.Tests.HookCliTests.RunAsync(Check).GetAwaiter().GetResult();
    }

    // Read-only check that agPod can find and call the running Antigravity's local API. Uses a temporary config.
    static async Task RunNativeProbe()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var endpoints = await NativeApi.DiscoverAsync(CancellationToken.None);
        sw.Stop();
        Console.WriteLine($"Language servers found: {endpoints.Length} in {sw.ElapsedMilliseconds} ms");
        Check(endpoints.Length > 0, "Antigravity's language server is discovered");
        foreach (var endpoint in endpoints)
        {
            Console.WriteLine($"Server {endpoint.ProcessId}: {endpoint.Ports.Length} loopback port(s)");
            using var api = new NativeApi(endpoint);
            using var result = await api.CallAsync("GetAllCascadeTrajectories", new { }, CancellationToken.None);
            int count = result.RootElement.GetProperty("trajectorySummaries").EnumerateObject().Count();
            Console.WriteLine($"Server {endpoint.ProcessId}: local API answered; {count} conversations.");
        }
    }

    static async Task RunAsync(string[] args)
    {
        const string permission = """[{"status":"CORTEX_STEP_STATUS_WAITING","requestedInteraction":{"permission":{"resource":{"action":"command","target":"Write-Output probe"},"actionDescription":"Probe"}}}]""";
        Check(Parse("[]").Count == 0, "Idle must not show approval");
        Check(Parse("""[{"status":"CORTEX_STEP_STATUS_WAITING"}]""").Count == 0, "WAITING alone is not approval");
        Check(Parse("""[{"status":"CORTEX_STEP_STATUS_WAITING","requestedInteraction":{"askQuestion":{"questions":[]}}}]""").Count == 0, "Questions must not become approvals");
        Check(Parse(permission.Replace("WAITING", "RUNNING")).Count == 0, "Automatically executing tools must not show approval");
        Check(Parse(permission.Replace("WAITING", "DONE")).Count == 0, "Resolved interactions must clear");

        var item = Parse(permission).Single();
        Check(item.CanRespond && item.Title == "Allow probe?" && item.Detail == "Write-Output probe", "Use exact native details with normalized title");
        Check(!Parse(permission, false).Single().CanRespond, "Unvalidated server must be notify-only");
        Check(Parse(permission.Replace("probe", "changed")).Single().Id != item.Id, "Changed request must have a different identity");

        // Verify title normalization rules
        Check(NativeApproval.FormatTitle("Running unit tests", "dotnet test") == "Allow running unit tests?", "Lowercase first char when second char is lowercase");
        Check(NativeApproval.FormatTitle("API call", "curl") == "Allow API call?", "Preserve acronyms when second char is uppercase");
        Check(NativeApproval.FormatTitle(".NET build", "dotnet build") == "Allow .NET build?", "Preserve special symbols");
        Check(NativeApproval.FormatTitle("", "dotnet test") == "Allow dotnet?", "Fallback to tool name when description empty");

        foreach (bool allow in new[] { true, false })
        {
            var payload = item.Response(allow);
            Check(payload["cascadeId"]!.GetValue<string>() == "conversation", "Correct conversation");
            Check(payload["interaction"]!["trajectoryId"]!.GetValue<string>() == "trajectory", "Correct trajectory");
            Check(payload["interaction"]!["permission"]!["allow"]!.GetValue<bool>() == allow, "Correct decision");
            Check(payload["interaction"]!["permission"]!["scope"]!.GetValue<string>() == "PERMISSION_SCOPE_ONCE", "Never persist grants");
        }

        Check(!Parse("""[{"status":"CORTEX_STEP_STATUS_WAITING","requestedInteraction":{"runCommand":{}},"runCommand":{"commandLine":"literal command"}}]""").Single().CanRespond, "Unvalidated variants must be notify-only");

        var state = PetStateManager.Instance;
        state.SyncNativeApprovals([item]);
        Check(state.IsApproval, "Native pending state set");
        Check(!state.CanAnswerApproval, "500ms guard prevents immediate button activation");
        
        await Task.Delay(550);
        Check(state.CanAnswerApproval, "Buttons enabled after 500ms guard");

        state.IsSubmittingApproval = true;
        Check(!state.CanAnswerApproval, "Submission disables buttons");
        state.IsSubmittingApproval = false;

        state.OnDoneMessage(new IpcMessage { Type = "done", State = PetState.Done });
        Check(state.IsApproval, "Completion of another tool must not hide a pending approval");

        state.SyncNativeApprovals([]);
        Check(state.IsDone && state.ActiveApproval == null, "Resume deferred lifecycle after resolution");

        state.SyncNativeApprovals(Parse(permission, false));
        Check(!state.CanAnswerApproval && state.VisibilityApprovalButtons == System.Windows.Visibility.Collapsed, "Fallback has no buttons");
        Check(state.ApprovalNoticeText == "Can't answer from the pod: Antigravity binary unverified", "Fallback shows reason");

        state.SyncNativeApprovals([]);

        // SettingsService and Configuration tests
        var defaultConfig = new AgyPet.Config.AppConfigData();
        Check(defaultConfig.ShowTrayIcon, "ShowTrayIcon default");
        Check(defaultConfig.Opacity >= 0.5 && defaultConfig.Opacity <= 1.0, "Opacity range");
        Check(defaultConfig.AllowDragging, "AllowDragging default");
        Check(defaultConfig.EnableAntigravity, "EnableAntigravity default");
        Check(defaultConfig.Theme == "System", "Theme default is System");

        var settings = AgyPet.Config.SettingsService.Instance;
        string oldTheme = settings.Theme;
        settings.Theme = "Dark";
        Check(AgyPet.Utils.ThemeHelper.IsDarkTheme(), "ThemeHelper reflects Dark setting");
        settings.Theme = "Light";
        Check(!AgyPet.Utils.ThemeHelper.IsDarkTheme(), "ThemeHelper reflects Light setting");
        settings.Theme = oldTheme;
        Check(AgyPet.Modules.ModuleRegistry.Modules.Count > 0, "Modules registered");
        Check(AgyPet.Modules.ModuleRegistry.Modules[0].Id == "antigravity", "Antigravity module present");

        // The Antigravity card goes idle after sitting at Ready, and wakes when work starts.
        bool oldAgy = settings.EnableAntigravity;
        settings.EnableAntigravity = true;
        var agy = AgyPet.Modules.ModuleRegistry.Modules[0] as AgyPet.Modules.IPodCardModule;
        var pet = PetStateManager.Instance;
        pet.ResetToReady();
        Check(!pet.IsIdle && agy!.Presentation.Visibility != AgyPet.Modules.CardVisibility.Hidden, "Antigravity stays visible right after Ready");
        pet.GoIdleNow();
        Check(pet.IsIdle && agy!.Presentation.Visibility == AgyPet.Modules.CardVisibility.Hidden, "Antigravity hides once idle");
        pet.CurrentState = PetState.Working;
        Check(!pet.IsIdle && agy!.Presentation.Visibility != AgyPet.Modules.CardVisibility.Hidden, "Antigravity wakes when work starts");
        pet.ResetToReady();
        settings.EnableAntigravity = oldAgy;

        // Test change notifications and atomic save with unknown keys preservation
        bool notified = false;
        double notifiedVal = 0.0;
        void OnConfigChanged(object? s, AgyPet.Config.AppConfigData cfg) { notified = true; notifiedVal = cfg.Opacity; }
        settings.ConfigChanged += OnConfigChanged;
        double oldOpacity = settings.Opacity;
        settings.Opacity = 0.85;
        Check(notified && Math.Abs(notifiedVal - 0.85) < 0.001, "ConfigChanged event fires on setting update");
        settings.ConfigChanged -= OnConfigChanged;
        settings.Opacity = oldOpacity;

        // Test unknown keys preservation
        string testConfigPath = Path.Combine(Path.GetTempPath(), $"agpod-test-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(testConfigPath, "{\"CustomKey\": \"CustomValue123\", \"Opacity\": 0.9}");
            var loaded = JsonSerializer.Deserialize<AgyPet.Config.AppConfigData>(File.ReadAllText(testConfigPath))!;
            Check(loaded.ExtensionData != null && loaded.ExtensionData.ContainsKey("CustomKey"), "Deserializes unknown keys into ExtensionData");
            loaded.Opacity = 0.95;
            string resaved = JsonSerializer.Serialize(loaded);
            Check(resaved.Contains("CustomKey") && resaved.Contains("CustomValue123"), "Preserves unknown keys on reserialization");
        }
        finally
        {
            if (File.Exists(testConfigPath)) File.Delete(testConfigPath);
        }

        var (hookStatus, _) = AgyPet.Install.HookInstaller.GetDetailedStatus(DateTime.UtcNow);
        Check(!string.IsNullOrWhiteSpace(hookStatus), "Hook status reporting works");

        // ConversationTracker / PetStateManager: Done title & non-resurrection after ResetToReady, plus Antigravity 2.0 edit tools
        pet.ResetToReady();
        var conv = pet.GetOrCreateConversation("conv-done-test");
        conv.Title = "My chat title";
        conv.ChatName = "My chat title";
        conv.State = PetState.Working;
        pet.UpdatePriorityState();
        Check(pet.CurrentState == PetState.Working, "ConversationTracker enters Working");

        conv.State = PetState.Done;
        conv.LastTaskFinishedTime = DateTime.UtcNow;
        pet.UpdatePriorityState();
        Check(pet.CurrentState == PetState.Done && pet.CurrentTitle == "Task finished", "ConversationTracker Done uses Task finished title");

        pet.ResetToReady();
        Check(pet.IsReady && conv.State == PetState.Ready, "ResetToReady clears finished conversation state");
        pet.UpdatePriorityState();
        Check(pet.IsReady, "UpdatePriorityState does not resurrect dismissed Done state");

        pet.OnPreInvocation(new IpcMessage { Type = "pre-invocation", Project = "pod" });
        pet.OnPostTool(new IpcMessage { Type = "post-tool", Tool = "edit_file", Detail = "a.cs" });
        pet.OnPostTool(new IpcMessage { Type = "post-tool", Tool = "write_file", Detail = "b.cs" });
        Check(pet.EditCount == 2, "OnPostTool counts Antigravity 2.0 edit_file and write_file");
        pet.ResetToReady();
        pet.Conversations.Remove(conv);

        Console.WriteLine("Approval parser, title normalization, 500ms guard, response payload, fallback, settings, modules and state tests passed.");

        if (args.Contains("--live"))
        {
            var endpoints = await NativeApi.DiscoverAsync(CancellationToken.None);
            Check(endpoints.Length > 0, "Live process discovery");
            foreach (var endpoint in endpoints)
            {
                using var api = new NativeApi(endpoint);
                using var result = await api.CallAsync("GetAllCascadeTrajectories", new { }, CancellationToken.None);
                int count = result.RootElement.GetProperty("trajectorySummaries").EnumerateObject().Count();
                Console.WriteLine($"Live local API discovery passed; {count} conversations.");
            }
        }

        if (args.Contains("--deny-probe"))
        {
            string cascadeId = File.ReadAllText("obj/probe-cascade.txt").Trim();
            var endpoints = await NativeApi.DiscoverAsync(CancellationToken.None);
            Check(endpoints.Length == 1, "Expected one installed Antigravity test server");
            
            Directory.CreateDirectory(Path.GetDirectoryName(NativeApprovalMonitor.CapabilityPath)!);
            File.WriteAllText(NativeApprovalMonitor.CapabilityPath,
                JsonSerializer.Serialize(new { binaryId = endpoints[0].BinaryId, permission = true }));

            using var monitor = new NativeApprovalMonitor();
            var waiting = new TaskCompletionSource<NativeApproval>(TaskCreationOptions.RunContinuationsAsynchronously);
            monitor.Updated += approvals =>
            {
                foreach (var approval in approvals)
                    if (approval.CascadeId == cascadeId && approval.Detail == "Write-Output \"POD_NATIVE_APPROVAL_PROBE\"") 
                        waiting.TrySetResult(approval);
            };
            monitor.Start();

            var target = await waiting.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Check(target.CanRespond, "Validated permission buttons enabled");
            Check(await monitor.RespondAsync(target, false), "Production adapter must confirm denial settlement");
            Check(!await monitor.RespondAsync(target, true), "Resolved stale request must not be answered again");

            using var api = new NativeApi(endpoints[0]);
            using var result = await api.CallAsync("GetCascadeTrajectory", new { cascadeId }, CancellationToken.None);
            var steps = result.RootElement.GetProperty("trajectory").GetProperty("steps");
            bool confirmed = false;
            foreach (var step in steps.EnumerateArray())
                if (step.TryGetProperty("completedInteractions", out var interactions))
                    foreach (var interaction in interactions.EnumerateArray())
                        if (interaction.TryGetProperty("response", out var response) && response.TryGetProperty("permission", out var decision))
                        {
                            Check(!decision.TryGetProperty("allow", out var allowed) || !allowed.GetBoolean(), "Native denial recorded");
                            confirmed = true;
                        }
            Check(confirmed, "Native completed interaction present");
            Console.WriteLine("Production monitor detected pending prompt, confirmed Deny, and rejected stale Allow.");
        }
    }

    static void RunUiProbe()
    {
        string cascadeId = File.ReadAllText("obj/probe-cascade.txt").Trim();
        var app = new System.Windows.Application();
        var xaml = System.Xml.Linq.XDocument.Load("App.xaml");
        var resources = xaml.Root!.Elements().Single();
        resources.Name = System.Xml.Linq.XName.Get("ResourceDictionary", "http://schemas.microsoft.com/winfx/2006/xaml/presentation");
        resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml");
        resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "controls", "clr-namespace:AgyPet.Controls;assembly=AgyPet");
        string resourceXaml = resources.ToString().Replace("pack://application:,,,/Assets/", "pack://application:,,,/AgyPet;component/Assets/");
        app.Resources = (System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(resourceXaml);
        var window = new AgyPet.MainWindow();
        bool clicked = false, finished = false;
        string? requestId = null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            var state = PetStateManager.Instance;
            if (!clicked && state.ActiveApproval?.Native is { } target && target.CascadeId == cascadeId)
            {
                Check(target.Detail == "Write-Output \"POD_NATIVE_APPROVAL_PROBE\"", "Only answer exact harmless UI probe");
                var card = window.GetCard("antigravity")!;
                if (card.IsMorphing || card.ActiveView is not AgyPet.Controls.PillContentView layer || layer.ViewModel.Approval?.Id != target.Id) return;
                Check(layer.ViewModel.CanAnswerApproval, "UI Allow button enabled");
                window.UpdateLayout();
                var image = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                image.Render(window);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                using (var file = File.Create("obj/native-approval-preview.png")) encoder.Save(file);
                requestId = target.Id;
                clicked = true;
                var button = (System.Windows.Controls.Button)layer.FindName("AllowButton");
                button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent, button));
            }
            else if (clicked && !state.IsSubmittingApproval && !state.PendingApprovals.Any(a => a.Id == requestId))
            {
                finished = true;
                timer.Stop();
                window.Close();
            }
            if (clock.Elapsed > TimeSpan.FromSeconds(40)) { timer.Stop(); window.Close(); }
        };
        timer.Start();
        app.Run(window);
        Check(clicked && finished, "Real pod Allow button must settle the native request");
        Console.WriteLine("Actual WPF Allow button settled the harmless native prompt; preview saved.");
    }

    static void RunUiStylePreview()
    {
        var app = new System.Windows.Application();
        var xaml = System.Xml.Linq.XDocument.Load("App.xaml");
        var resources = xaml.Root!.Elements().Single();
        resources.Name = System.Xml.Linq.XName.Get("ResourceDictionary", "http://schemas.microsoft.com/winfx/2006/xaml/presentation");
        resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml");
        resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "controls", "clr-namespace:AgyPet.Controls;assembly=AgyPet");
        app.Resources = (System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(resources.ToString()
            .Replace("pack://application:,,,/Assets/", "pack://application:,,,/AgyPet;component/Assets/"));
        var window = new AgyPet.MainWindow();
        // Exercise the restored UI without starting monitors, altering hooks or saving placement.
        const System.Reflection.BindingFlags privateInstance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var loaded = (System.Windows.RoutedEventHandler)typeof(AgyPet.MainWindow).GetMethod("MainWindow_Loaded", privateInstance)!.CreateDelegate(typeof(System.Windows.RoutedEventHandler), window);
        var closing = (System.ComponentModel.CancelEventHandler)typeof(AgyPet.MainWindow).GetMethod("MainWindow_Closing", privateInstance)!.CreateDelegate(typeof(System.ComponentModel.CancelEventHandler), window);
        window.Loaded -= loaded;
        window.Closing -= closing;
        window.IsHitTestVisible = false; // Keep physical cursor hover from changing a scripted preview.
        var host = (System.Windows.Controls.Grid)window.FindName("PodHost");
        var menu = host.ContextMenu!;
        var top = menu.Items.OfType<System.Windows.Controls.MenuItem>().ToArray();
        Check(top.Select(i => i.Header.ToString()).SequenceEqual(new[] { "Settings", "All modules", "Privacy mode", "Reset to Top-Center", "Uninstall Global Hooks", "Exit" }), "Compact top-level menu order");
        void Click(int index)
        {
            var p = PetStateManager.Instance.DemoPresets;
            switch (index)
            {
                case 0: p.ShowReadyDemo(false); break;
                case 1: p.ShowReadyDemo(true); break;
                case 2: p.ShowWorkingCollapsedDemo(); break;
                case 3: p.ShowWorkingExpandedDemo(); break;
                case 4: p.ShowApprovalDemo(); break;
                case 5: p.ShowApprovalTruncatedDemo(); break;
                case 6: p.ShowQuotaReachedDemo(false); break;
                case 7: p.ShowQuotaReachedDemo(true); break;
                case 8: p.ShowDoneDemo(false); break;
                case 9: p.ShowDoneDemo(true); break;
                case 10: p.ShowErrorDemo(false); break;
                case 11: p.ShowErrorDemo(true); break;
            }
        }
        var shellBorder = (System.Windows.Controls.Border)window.FindName("ShellBorder");
        var cardBorder = window.GetCard("antigravity")!;
        void Save(string name)
        {
            window.UpdateLayout();
            Check(shellBorder.CornerRadius == new System.Windows.CornerRadius(23), "Shell capsule radius");
            Check(cardBorder.CornerRadius == new System.Windows.CornerRadius(20), "Card capsule radius");
            Check(cardBorder.Width == 200 || cardBorder.Width == 40, "No content-derived Antigravity widths");
            Check(shellBorder.Width == cardBorder.Width + 6, "Three-DIP shell inset");
            var active = (AgyPet.Controls.PillContentView)cardBorder.ActiveView;
            if (PetStateManager.Instance.IsApproval && active.ViewModel.VisibilityApprovalButtons == System.Windows.Visibility.Visible)
            {
                var allow = (System.Windows.Controls.Button)active.FindName("AllowButton");
                var deny = (System.Windows.Controls.Button)active.FindName("DenyButton");
                Check(Math.Abs(allow.ActualWidth - deny.ActualWidth) < .01 && Math.Abs(allow.ActualWidth - 90) < .01, "Approval actions evenly fill the 184-DIP body with a four-DIP gap");
                foreach (var button in new[] { allow, deny })
                {
                    var bounds = button.TransformToAncestor(cardBorder).TransformBounds(new System.Windows.Rect(button.RenderSize));
                    Check(bounds.Left >= 0 && bounds.Right <= cardBorder.Width && bounds.Bottom <= cardBorder.Height, "Approval actions remain inside the smaller card");
                    Check(button.ActualHeight == 24, "Generic action height 24");
                }
            }
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var backdrop = new System.Windows.Media.DrawingVisual();
            using (var drawing = backdrop.RenderOpen())
                drawing.DrawRectangle(System.Windows.Media.Brushes.White, null, new System.Windows.Rect(0, 0, window.Width, window.Height));
            bitmap.Render(backdrop);
            bitmap.Render(window);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = File.Create("obj/" + name + ".png");
            encoder.Save(file);
        }
        int phase = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        bool MorphSettled() => !window.IsAnimating || clock.Elapsed.TotalSeconds > 1.2;
        byte[]? motionPixels = null;
        timer.Tick += (_, _) =>
        {
            switch (phase)
            {
                case 0:
                    Click(0); // Mini
                    phase = -1; clock.Restart(); break;
                case -1 when clock.Elapsed.TotalSeconds > 1.2 && MorphSettled():
                    Check(cardBorder.Width == 40 && cardBorder.Height == 40, "Mini stays 40 square");
                    Save("ready-mini-demo");
                    {
                        var bmp = CaptureWindowBitmap(window);
                        var px = SaveMeshBitmap(bmp, "mesh-ready");
                        AssertReadyMiniPixels(window, cardBorder, px);
                        AssertCardCornersClipped(window, cardBorder, px);
                    }
                    Click(1); // Ready (Expanded)
                    phase = 1; clock.Restart(); break;
                case 1 when clock.Elapsed.TotalSeconds > 0.4 && MorphSettled():
                    Check(shellBorder.Height == 46.0, "Shell height fixed at 46");
                    Check(cardBorder.Width == 200.0, "Antigravity uses the fixed Large width");
                    Save("ready-expanded-demo");
                    Click(2); // Working (Collapsed)
                    phase = 2; clock.Restart(); break;
                case 2 when clock.Elapsed.TotalSeconds > 1.2 && MorphSettled():
                    Check(shellBorder.Height == 46.0, "Shell height fixed at 46");
                    Check(cardBorder.Height == 40.0, "Working collapsed card height 40");
                    Check(((System.Windows.Media.SolidColorBrush)cardBorder.Background).Color == AgyPet.Controls.PodVisualSpec.GetCardColor(PetState.Working), "Working card color");
                    Save("working-softened-bright");
                    {
                        var bmp = CaptureWindowBitmap(window);
                        var px = SaveMeshBitmap(bmp, "mesh-working");
                        AssertWorkingNormalPixels(window, cardBorder, px);
                        AssertCardCornersClipped(window, cardBorder, px);
                        motionPixels = px;
                    }
                    phase = 21; clock.Restart(); break;
                case 21 when clock.Elapsed.TotalSeconds > 0.5:
                    {
                        var bmp = CaptureWindowBitmap(window);
                        int stride = bmp.PixelWidth * 4;
                        var px2 = new byte[bmp.PixelHeight * stride];
                        bmp.CopyPixels(px2, stride, 0);
                        Check(!motionPixels!.SequenceEqual(px2), "Working frames 500 ms apart differ (motion running)");
                    }
                    Click(3); // Working (Expanded)
                    phase = 3; clock.Restart(); break;
                case 3 when clock.Elapsed.TotalSeconds > 1.2 && MorphSettled():
                    Check(shellBorder.Height == 46.0, "Shell height fixed at 46");
                    Check(cardBorder.Height >= 61.0, "Expanded card fits its header, title and present content");
                    Check(cardBorder.CornerRadius == new System.Windows.CornerRadius(20), "Generic capsule radius 20");
                    Save("working-expanded-softened");
                    {
                        var bmp = CaptureWindowBitmap(window);
                        var px = SaveMeshBitmap(bmp, "mesh-working-expanded");
                        AssertCardCornersClipped(window, cardBorder, px);
                    }
                    Click(4); // Approval
                    phase = 4; clock.Restart(); break;
                case 4 when clock.Elapsed.TotalSeconds > 2.0 && MorphSettled():
                    Check(shellBorder.Height == 46.0, "Shell height fixed at 46");
                    Check(cardBorder.Height >= 61.0, "Expanded card fits its header, title and present content");
                    Check(((System.Windows.Media.SolidColorBrush)cardBorder.Background).Color == AgyPet.Controls.PodVisualSpec.GetCardColor(PetState.NeedsApproval), "Approval card color");
                    Check(PetStateManager.Instance.IsApprovalDemo && PetStateManager.Instance.PendingCount == 0, "Demo is not a real permission request");
                    Save("approval-softened-demo");
                    {
                        
Check(!cardBorder.MeshSurface!.IsAnimating, "Approval settled IsAnimating is false");
                        var bmp = CaptureWindowBitmap(window);
                        var px = SaveMeshBitmap(bmp, "mesh-approval");
                        AssertStateMeanHueAndFaintBlobs(window, cardBorder, px, AntigravityMeshPalettes.Orange, 25.5, 0);
                        AssertCardCornersClipped(window, cardBorder, px);
                        motionPixels = px;
                    }
                    phase = 401; clock.Restart(); break;
                case 401 when clock.Elapsed.TotalSeconds > 0.5:
                    {
                        Check(!cardBorder.MeshSurface!.IsAnimating, "Approval settled IsAnimating remains false");
                        var bmp = CaptureWindowBitmap(window);
                        int stride = bmp.PixelWidth * 4;
                        var px2 = new byte[bmp.PixelHeight * stride];
                        bmp.CopyPixels(px2, stride, 0);
                        Check(motionPixels!.SequenceEqual(px2), "Approval frames 500 ms apart are identical (paused)");
                    }
                    Click(5); // Approval (Truncated Command)
                    phase = 41; clock.Restart(); break;
                case 41 when clock.Elapsed.TotalSeconds > 0.4 && MorphSettled():
                    Check(cardBorder.Height >= 61.0, "Expanded card fits its header, title and present content");
                    Save("approval-truncated-demo");
                    // Test 2-line title
                    PetStateManager.Instance.CurrentTitle = "Allow publishing the self-contained WinExe binary to the local app data folder?";
                    PetStateManager.Instance.CurrentDetail = "dotnet test --configuration Release";
                    phase = 42; clock.Restart(); break;
                case 42 when clock.Elapsed.TotalSeconds > 0.4 && MorphSettled():
                    Save("approval-long-title-demo");
                    var layer = (AgyPet.Controls.PillContentView)cardBorder.ActiveView;
                    ((System.Windows.Controls.Button)layer.FindName("AllowButton")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    Check(PetStateManager.Instance.IsReady && !PetStateManager.Instance.IsApprovalDemo, "Demo button resets without native submission");
                    Click(6); // Quota Reached
                    phase = 6; clock.Restart(); break;
                case 6 when clock.Elapsed.TotalSeconds > 1.2 && MorphSettled():
                    Check(cardBorder.Height == 40.0, "Quota collapsed height 40");
                    Check(((System.Windows.Media.SolidColorBrush)cardBorder.Background).Color == AgyPet.Controls.PodVisualSpec.GetCardColor(PetState.QuotaReached), "Quota card color");
                    Save("quota-softened");
                    {
                        Check(!cardBorder.MeshSurface!.IsAnimating, "Quota settled IsAnimating is false");
                        var bmp = CaptureWindowBitmap(window);
                        var px = SaveMeshBitmap(bmp, "mesh-quota");
                        AssertStateMeanHueAndFaintBlobs(window, cardBorder, px, AntigravityMeshPalettes.Pink, 328.9, 3);
                        AssertCardCornersClipped(window, cardBorder, px);
                        motionPixels = px;
                    }
                    phase = 601; clock.Restart(); break;
                case 601 when clock.Elapsed.TotalSeconds > 0.5:
                    {
                        Check(!cardBorder.MeshSurface!.IsAnimating, "Quota settled IsAnimating remains false");
                        var bmp = CaptureWindowBitmap(window);
                        int stride = bmp.PixelWidth * 4;
                        var px2 = new byte[bmp.PixelHeight * stride];
                        bmp.CopyPixels(px2, stride, 0);
                        Check(motionPixels!.SequenceEqual(px2), "Quota frames 500 ms apart are identical (paused)");
                    }
                    Click(7); // Quota Reached (Expanded)
                    phase = 7; clock.Restart(); break;
                case 7 when clock.Elapsed.TotalSeconds > 0.4 && MorphSettled():
                    Check(cardBorder.Height >= 61.0, "Expanded card fits its header, title and present content");
                    Save("quota-expanded-demo");
                    Click(8); // Task Finished
                    phase = 8; clock.Restart(); break;
                case 8 when clock.Elapsed.TotalSeconds > 1.2 && MorphSettled():
                    Check(cardBorder.Height == 40.0, "Done collapsed height 40");
                    Check(((System.Windows.Media.SolidColorBrush)cardBorder.Background).Color == AgyPet.Controls.PodVisualSpec.GetCardColor(PetState.Done), "Done card color");
                    Save("done-softened");
                    {
                        Check(!cardBorder.MeshSurface!.IsAnimating, "Done settled IsAnimating is false");
                        var bmp = CaptureWindowBitmap(window);
                        var px = SaveMeshBitmap(bmp, "mesh-done");
                        AssertStateMeanHueAndFaintBlobs(window, cardBorder, px, AntigravityMeshPalettes.Green, 132.7, 2);
                        AssertCardCornersClipped(window, cardBorder, px);
                        motionPixels = px;
                    }
                    phase = 801; clock.Restart(); break;
                case 801 when clock.Elapsed.TotalSeconds > 0.5:
                    {
                        Check(!cardBorder.MeshSurface!.IsAnimating, "Done settled IsAnimating remains false");
                        var bmp = CaptureWindowBitmap(window);
                        int stride = bmp.PixelWidth * 4;
                        var px2 = new byte[bmp.PixelHeight * stride];
                        bmp.CopyPixels(px2, stride, 0);
                        Check(motionPixels!.SequenceEqual(px2), "Done frames 500 ms apart are identical (paused)");
                    }
                    Click(9); // Task Finished (Expanded)
                    phase = 9; clock.Restart(); break;
                case 9 when clock.Elapsed.TotalSeconds > 0.4 && MorphSettled():
                    Check(cardBorder.Height >= 61.0, "Expanded card fits its header, title and present content");
                    Save("done-expanded-demo");
                    Click(10); // Task Failed
                    phase = 10; clock.Restart(); break;
                case 10 when clock.Elapsed.TotalSeconds > 1.2 && MorphSettled():
                    Check(cardBorder.Height == 40.0, "Error collapsed height 40");
                    Check(((System.Windows.Media.SolidColorBrush)cardBorder.Background).Color == AgyPet.Controls.PodVisualSpec.GetCardColor(PetState.Error), "Error card color");
                    Save("error-softened");
                    {
                        Check(!cardBorder.MeshSurface!.IsAnimating, "Error settled IsAnimating is false");
                        var bmp = CaptureWindowBitmap(window);
                        var px = SaveMeshBitmap(bmp, "mesh-error");
                        AssertStateMeanHueAndFaintBlobs(window, cardBorder, px, AntigravityMeshPalettes.Red, 352.8, -1);
                        AssertCardCornersClipped(window, cardBorder, px);
                        motionPixels = px;
                    }
                    phase = 1001; clock.Restart(); break;
                case 1001 when clock.Elapsed.TotalSeconds > 0.5:
                    {
                        Check(!cardBorder.MeshSurface!.IsAnimating, "Error settled IsAnimating remains false");
                        var bmp = CaptureWindowBitmap(window);
                        int stride = bmp.PixelWidth * 4;
                        var px2 = new byte[bmp.PixelHeight * stride];
                        bmp.CopyPixels(px2, stride, 0);
                        Check(motionPixels!.SequenceEqual(px2), "Error frames 500 ms apart are identical (paused)");
                    }
                    Click(11); // Task Failed (Expanded)
                    phase = 11; clock.Restart(); break;
                case 11 when clock.Elapsed.TotalSeconds > 0.5:
                    Check(cardBorder.Height >= 61.0, "Expanded card fits its header, title and present content");
                    Save("error-expanded-demo");
                    AssertLauncherMeshFrames(window);
                    window.StartDemoCycle();
                    phase = 12; clock.Restart(); break;
                case 12 when clock.Elapsed.TotalSeconds > 5.8:
                    if (PetStateManager.Instance.IsWorkingCollapsed) { phase = 13; break; }
                    if (clock.Elapsed.TotalSeconds > 7.5) Check(PetStateManager.Instance.IsWorkingCollapsed, "Cycle reaches collapsed Working");
                    break;
                case 13 when clock.Elapsed.TotalSeconds > 11.6:
                    if (PetStateManager.Instance.IsWorkingExpanded)
                    {
                        timer.Stop(); window.Close(); phase = 14; break;
                    }
                    if (clock.Elapsed.TotalSeconds > 14.0) Check(PetStateManager.Instance.IsWorkingExpanded, "Cycle continues to expanded Working");
                    break;
            }
        };
        timer.Start(); app.Run(window);
        Check(phase == 14, "UI preview completed");
        Console.WriteLine("Menu, safe Approval demo, quota reached, shell/card geometry, and repeating demo cycle smoke checks passed; previews saved.");
    }

    static System.Windows.Application CreateTestApp()
    {
        AgyPet.Controls.AodView.AnimationsEnabled = false; // read final sizes without waiting for animations
        var app = new System.Windows.Application();
        var xaml = System.Xml.Linq.XDocument.Load("App.xaml");
        var resources = xaml.Root!.Elements().Single();
        resources.Name = System.Xml.Linq.XName.Get("ResourceDictionary", "http://schemas.microsoft.com/winfx/2006/xaml/presentation");
        resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml");
        resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "controls", "clr-namespace:AgyPet.Controls;assembly=AgyPet");
        app.Resources = (System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(resources.ToString()
            .Replace("pack://application:,,,/Assets/", "pack://application:,,,/AgyPet;component/Assets/"));
        return app;
    }

    // Creates the pod without starting monitors, hooks, tray or saving placement.
    static AgyPet.MainWindow CreateQuietPod()
    {
        var window = new AgyPet.MainWindow();
        window.SuppressFullscreenCheck = true;
        const System.Reflection.BindingFlags privateInstance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var loaded = (System.Windows.RoutedEventHandler)typeof(AgyPet.MainWindow).GetMethod("MainWindow_Loaded", privateInstance)!.CreateDelegate(typeof(System.Windows.RoutedEventHandler), window);
        var closing = (System.ComponentModel.CancelEventHandler)typeof(AgyPet.MainWindow).GetMethod("MainWindow_Closing", privateInstance)!.CreateDelegate(typeof(System.ComponentModel.CancelEventHandler), window);
        window.Loaded -= loaded;
        window.Closing -= closing;
        window.IsHitTestVisible = false; // Keep physical cursor hover from changing a scripted run.
        return window;
    }

    sealed class ProbeCardModule : AgyPet.Modules.IPodCardModule
    {
        public string Id => "probe";
        public string Name => "Probe";
        public string Description => "Test card";
        public bool IsEnabled { get; set; } = true;
        public bool HasSettings => false;
        public AgyPet.Controls.NormalPodSize NormalSize => AgyPet.Controls.NormalPodSize.Medium;
        public AgyPet.Modules.CardVisibility Visibility { get; private set; } = AgyPet.Modules.CardVisibility.Hidden;
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }
        public event EventHandler? PresentationChanged;
        public AgyPet.Modules.CardPresentation Presentation => Visibility == AgyPet.Modules.CardVisibility.Hidden
            ? AgyPet.Modules.CardPresentation.Hidden
            : new(Visibility, System.Windows.Media.Color.FromRgb(0x9F, 0xEE, 0xFF), Visibility.ToString());
        public void Set(AgyPet.Modules.CardVisibility visibility) { Visibility = visibility; PresentationChanged?.Invoke(this, EventArgs.Empty); }
        public System.Windows.FrameworkElement CreateContentView() => new System.Windows.Controls.Border { MinHeight = 120 };
        public void ApplyContent(System.Windows.FrameworkElement view) { }
        public void SetHovered(bool hovered) { }
        public void OnCardClicked() { }
    }

    static void RunUiHostTest()
    {
        var app = CreateTestApp();
        var probe = new ProbeCardModule();
        AgyPet.Modules.ModuleRegistry.Modules.Add(probe);
        var settings = AgyPet.Config.SettingsService.Instance;
        bool agWasEnabled = settings.EnableAntigravity;
        if (!agWasEnabled) settings.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();

        var window = CreateQuietPod();
        var shell = (System.Windows.Controls.Border)window.FindName("ShellBorder");
        var ag = window.GetCard("antigravity")!;
        var pc = window.GetCard("probe")!;
        double ScreenX(System.Windows.FrameworkElement e) => System.Windows.Controls.Canvas.GetLeft(e) + window.Left;
        double agX = 0;
        int phase = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool Settled() => clock.Elapsed.TotalSeconds > 0.45 && !window.IsAnimating;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 6) { timer.Stop(); window.Close(); return; }
            switch (phase)
            {
                case 0 when Settled():
                    Check(pc.Visibility == System.Windows.Visibility.Collapsed && ag.Width == 40, "Antigravity Mini alone");
                    Check(shell.Width == 46, "Mini shell is 46 wide");
                    probe.Set(AgyPet.Modules.CardVisibility.Normal);
                    phase = 1; clock.Restart(); break;
                case 1 when Settled():
                    Check(pc.Width == 150 && pc.Height == 40, "Probe uses the Medium preset");
                    Check(shell.Width == 40 + 3 + 150 + 6, "Mini + M shell is 199 wide");
                    Check(Math.Abs(ScreenX(pc) - (ScreenX(ag) + 40 + 3)) < .01, "Cards sit side by side with a 3-DIP gap");
                    PetStateManager.Instance.ShowApprovalDemo();
                    phase = 2; clock.Restart(); break;
                case 2 when Settled():
                    Check(ag.Width == 200 && shell.Width == 200 + 3 + 150 + 6, "L + M shell is 359 wide");
                    agX = ScreenX(ag);
                    probe.Set(AgyPet.Modules.CardVisibility.Expanded);
                    phase = 3; clock.Restart(); break;
                case 3 when Settled():
                    Check(Math.Abs(ScreenX(ag) - agX) < .01, "Approval card stays still while another card expands");
                    Check(pc.Height >= 120 && ag.Height >= 61, "Both cards can be expanded at once");
                    Check(window.Height >= pc.Height + 19, "Host is tall enough for the tallest card");
                    probe.Set(AgyPet.Modules.CardVisibility.Hidden);
                    phase = 4; clock.Restart(); break;
                case 4 when Settled():
                    Check(Math.Abs(ScreenX(ag) - agX) < .01, "Approval card stays still while another card hides");
                    Check(shell.Width == 206, "Shell shrinks to the remaining card");
                    PetStateManager.Instance.ResetToReady();
                    phase = 5; clock.Restart(); break;
                case 5 when Settled():
                    double shellCenter = System.Windows.Controls.Canvas.GetLeft(shell) + window.Left + shell.Width / 2;
                    var wa = System.Windows.SystemParameters.WorkArea;
                    Check(Math.Abs(shellCenter - (wa.Left + wa.Width / 2)) < 1, $"Shell re-centres after the approval resolves (centre {shellCenter}, expected {wa.Left + wa.Width / 2}, shell {shell.Width}, ag {ag.Width}, winLeft {window.Left}, winW {window.Width})");
                    settings.EnableAntigravity = false;
                    phase = 6; clock.Restart(); break;
                case 6 when Settled():
                    Check(window.Visibility == System.Windows.Visibility.Hidden, "Pod hides when no card is visible");
                    probe.Set(AgyPet.Modules.CardVisibility.Normal);
                    phase = 7; clock.Restart(); break;
                case 7 when Settled():
                    Check(window.Visibility == System.Windows.Visibility.Visible && shell.Width == 156, "Pod reappears with the M card alone");
                    timer.Stop(); window.Close(); phase = 8; break;
            }
        };
        try
        {
            timer.Start();
            app.Run(window);
        }
        finally
        {
            settings.EnableAntigravity = agWasEnabled;
            AgyPet.Modules.ModuleRegistry.Modules.Remove(probe);
        }
        Check(phase == 8, $"Host test completed (stopped at phase {phase})");
        Console.WriteLine("Multi-card host: side-by-side widths, approval anchoring, re-centring and hide-when-empty checks passed.");
    }

    static void RunUiCalendarTest()
    {
        var app = CreateTestApp();
        var module = (AgyPet.Modules.Calendar.CalendarModule)AgyPet.Modules.ModuleRegistry.Get("calendar")!;
        module.UseServices(new AgyPet.Modules.Calendar.CalendarServices
        {
            Secrets = new AgyPet.Security.MemorySecretStore(),
            Zone = () => TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"),
            Culture = () => new System.Globalization.CultureInfo("en-US", false),
            OpenUri = _ => { },
            ShowReminder = (_, _, _, _, _) => { },
            RemoveReminder = _ => { },
            UseSystemEvents = false
        });
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        var shell = (System.Windows.Controls.Border)window.FindName("ShellBorder");
        var ag = window.GetCard("antigravity")!;
        var cal = window.GetCard("calendar")!;
        var kinds = new[]
        {
            AgyPet.Modules.Calendar.CalendarDemoKind.Upcoming,
            AgyPet.Modules.Calendar.CalendarDemoKind.StartingNow,
            AgyPet.Modules.Calendar.CalendarDemoKind.InPersonExpanded,
            AgyPet.Modules.Calendar.CalendarDemoKind.EndingSoon,
            AgyPet.Modules.Calendar.CalendarDemoKind.MeetingExpanded,
            AgyPet.Modules.Calendar.CalendarDemoKind.LongEventMini,
            AgyPet.Modules.Calendar.CalendarDemoKind.Birthday,
            AgyPet.Modules.Calendar.CalendarDemoKind.Privacy,
            AgyPet.Modules.Calendar.CalendarDemoKind.Overlap
        };

        void Save(string name)
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var backdrop = new System.Windows.Media.DrawingVisual();
            using (var drawing = backdrop.RenderOpen())
                drawing.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xB4, 0xB4, 0xB4)), null, new System.Windows.Rect(0, 0, window.Width, window.Height));
            bitmap.Render(backdrop);
            bitmap.Render(window);
            // Crop to the pod so the preview is easy to inspect.
            double left = System.Windows.Controls.Canvas.GetLeft(shell) - 12;
            var crop = new System.Windows.Int32Rect((int)Math.Max(0, left), 0, (int)Math.Min(window.Width - Math.Max(0, left), shell.Width + 24), (int)window.Height);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.CroppedBitmap(bitmap, crop)));
            using var file = File.Create("obj/calendar-" + name + ".png");
            encoder.Save(file);
        }

        T? Find<T>(System.Windows.DependencyObject root, string name) where T : System.Windows.FrameworkElement
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child is T fe && fe.Name == name) return fe;
                if (Find<T>(child, name) is { } found) return found;
            }
            return null;
        }

        int index = -1;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 8) { timer.Stop(); window.Close(); return; }
            if (clock.Elapsed.TotalSeconds < 0.45 || window.IsAnimating) return;
            if (index >= 0)
            {
                var kind = kinds[index];
                var view = (AgyPet.Controls.CalendarCardView)cal.ActiveView;
                bool mini = kind == AgyPet.Modules.Calendar.CalendarDemoKind.LongEventMini;
                Check(cal.Width == (mini ? 40 : 150), $"{kind}: calendar card uses {(mini ? "Mini" : "the Medium preset")} (got {cal.Width})");
                Check(shell.Width == ag.Width + 3 + cal.Width + 6, $"{kind}: side by side with Antigravity");
                bool expanded = kind is AgyPet.Modules.Calendar.CalendarDemoKind.InPersonExpanded or AgyPet.Modules.Calendar.CalendarDemoKind.MeetingExpanded or AgyPet.Modules.Calendar.CalendarDemoKind.Privacy;
                Check(expanded ? cal.Height > 61 : cal.Height == 40, $"{kind}: height {cal.Height}");
                if (kind is AgyPet.Modules.Calendar.CalendarDemoKind.MeetingExpanded)
                {
                    var join = Find<System.Windows.Controls.Button>(view, "JoinButton")!;
                    var more = Find<System.Windows.Controls.Button>(view, "MoreButton")!;
                    Check(Math.Abs(join.ActualWidth - 65) < .5 && Math.Abs(more.ActualWidth - 65) < .5 && join.ActualHeight == 24, $"paired actions are 65 × 24 (got {join.ActualWidth} × {join.ActualHeight})");
                    var bounds = join.TransformToAncestor(cal).TransformBounds(new System.Windows.Rect(join.RenderSize));
                    Check(bounds.Right <= 150 - 8 + .01 && bounds.Bottom <= cal.Height - 8 + .01, "actions sit inside the card padding");
                    Check(Find<System.Windows.Controls.TextBlock>(view, "MeetingText")!.Text == "meet.google.com/abc-pqr-xyz", "meeting link row");
                    Check(Find<System.Windows.Controls.TextBlock>(view, "JoinLabel")!.Text is "Join Now" or "Join", "join label");
                }
                if (kind is AgyPet.Modules.Calendar.CalendarDemoKind.InPersonExpanded)
                {
                    Check(Find<System.Windows.FrameworkElement>(view, "MeetingRow")!.Visibility != System.Windows.Visibility.Visible, "rows without data are hidden");
                    Check(Find<System.Windows.Controls.TextBlock>(view, "LocationText")!.Text.StartsWith("Lab 204"), "location row");
                }
                if (kind is AgyPet.Modules.Calendar.CalendarDemoKind.Privacy)
                {
                    Check(Find<System.Windows.Controls.TextBlock>(view, "ExpandedTitle")!.Text == "Busy", "privacy title");
                    Check(Find<System.Windows.FrameworkElement>(view, "JoinButton")!.Visibility == System.Windows.Visibility.Visible, "privacy keeps Join");
                }
                Save(kind.ToString());
            }
            index++;
            if (index == kinds.Length)
            {
                module.StopDemo();
                timer.Stop();
                window.Close();
                return;
            }
            module.ShowDemo(kinds[index]);
            clock.Restart();
        };
        timer.Start();
        app.Run(window);
        Check(index == kinds.Length, $"Calendar UI test completed (stopped at {index})");
        Console.WriteLine("Calendar card: Medium/Mini geometry beside Antigravity, expanded rows, 65 × 24 actions and privacy checks passed; previews saved to obj/calendar-*.png.");
    }

    static void RunUiCalendarMiniTest()
    {
        var app = CreateTestApp();
        var module = (AgyPet.Modules.Calendar.CalendarModule)AgyPet.Modules.ModuleRegistry.Get("calendar")!;
        module.UseServices(new AgyPet.Modules.Calendar.CalendarServices
        {
            Secrets = new AgyPet.Security.MemorySecretStore(),
            Zone = () => TimeZoneInfo.FindSystemTimeZoneById("America/New_York"),
            Culture = () => new System.Globalization.CultureInfo("en-US", false),
            OpenUri = _ => { },
            ShowReminder = (_, _, _, _, _) => { },
            RemoveReminder = _ => { },
            UseSystemEvents = false
        });

        var s = AgyPet.Config.SettingsService.Instance;
        s.EnableAntigravity = false;
        s.DeveloperMode = true; // unlocks Calendar
        s.CalendarEnabled = true;
        s.CaptivePortalEnabled = false;
        s.PomodoroEnabled = false;
        s.ScreenshotsEnabled = false;
        s.DownloadsEnabled = false;
        s.UpdateAod(a =>
        {
            a.Enabled = true;
            a.Trigger = AgyPet.Config.AodTrigger.Always;
            a.Minis.Clear();
            a.Minis["datetime"] = false;
            a.Minis["battery"] = false;
            a.Minis["calendar.today"] = true;
            a.Minis["captiveportal.wifi"] = false;
            a.Minis["pomodoro.focus"] = false;
        });
        AgyPet.State.PetStateManager.Instance.ResetToReady();

        var window = CreateQuietPod();
        var aod = window.AodView;

        module.ShowDemo(AgyPet.Modules.Calendar.CalendarDemoKind.TodayMini);
        window.RefreshAod();
        aod.Expand(module.TodayMini);

        int step = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };

        void Save()
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.Width * 2), (int)Math.Ceiling(window.Height * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
            var backdrop = new System.Windows.Media.DrawingVisual();
            using (var drawing = backdrop.RenderOpen()) drawing.DrawRectangle(System.Windows.Media.Brushes.WhiteSmoke, null, new System.Windows.Rect(0, 0, window.Width, window.Height));
            bitmap.Render(backdrop);
            bitmap.Render(window);
            double left = Math.Max(0, System.Windows.Controls.Canvas.GetLeft(aod) - 12);
            var crop = new System.Windows.Int32Rect((int)(left * 2), 0, (int)(Math.Min(window.Width - left, aod.Width + 24) * 2), Math.Min((int)(window.Height * 2), (int)(aod.ExpandedMiniHeight * 2) + 20));
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.CroppedBitmap(bitmap, crop)));
            Directory.CreateDirectory("obj");
            using var output = File.Create("obj/aod-calendar-today.png");
            encoder.Save(output);
        }

        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 6) { timer.Stop(); window.Close(); return; }
            if (clock.Elapsed.TotalSeconds < 0.5 || window.IsAnimating) return;
            switch (step)
            {
                case 0:
                    window.RefreshAod();
                    aod.Expand(module.TodayMini);
                    step++;
                    clock.Restart();
                    break;
                case 1:
                    window.UpdateLayout();
                    Check(Math.Abs(aod.ExpandedFrame.ActualWidth - 161) <= 5, $"frame width 161 ± 5 (got {aod.ExpandedFrame.ActualWidth})");
                    Check(Math.Abs(aod.ExpandedFrame.ActualHeight - 254) <= 2, $"frame height 254 ± 2 (got {aod.ExpandedFrame.ActualHeight})");
                    Check(Math.Abs(aod.ActualWidth - 215) <= 5, $"shell width 215 ± 5, mini + both shell buttons (got {aod.ActualWidth})");

                    var todayView = (AgyPet.Controls.TodayEventsView)aod.ExpandedCustomView!;
                    Check(todayView.RowButtons.Count == 4, $"4 rows in expanded view (got {todayView.RowButtons.Count})");
                    Check(todayView.RowButtons[0].ActualHeight == 38, $"row 0 height 38 (got {todayView.RowButtons[0].ActualHeight})");
                    Check(todayView.RowButtons[1].ActualHeight == 38, $"row 1 height 38 (got {todayView.RowButtons[1].ActualHeight})");
                    Check(todayView.RowButtons[2].ActualHeight == 38, $"row 2 height 38 (got {todayView.RowButtons[2].ActualHeight})");
                    Check(todayView.RowButtons[3].ActualHeight == 54, $"joinable row height 54 (got {todayView.RowButtons[3].ActualHeight})");

                    var joinBtn = todayView.JoinButton;
                    Check(joinBtn != null, "Join now button present in joinable row");
                    Check(Math.Abs(joinBtn!.ActualHeight - 15) <= 1, $"Join now pill height 15 (got {joinBtn.ActualHeight})");
                    Check(joinBtn.HorizontalAlignment == System.Windows.HorizontalAlignment.Right, "Join now pill is right-aligned");

                    Check(todayView.OpenCalendarButton != null && todayView.OpenCalendarButton.ActualHeight == 24, "Open Calendar is 24 high");
                    Check(Math.Abs(aod.ActualHeight - AgyPet.Controls.PodVisualSpec.AodShellHeight) < 0.5, $"shell keeps its height while a mini is expanded (got {aod.ActualHeight})");

                    Save();
                    // Animated: collapse, expand again, and check the frame grows from the pill to its full height.
                    AgyPet.Controls.AodView.AnimationsEnabled = true;
                    aod.CollapseExpanded();
                    aod.Expand(module.TodayMini);
                    window.UpdateLayout();
                    if (System.Windows.SystemParameters.ClientAreaAnimation)
                        Check(aod.ExpandedFrame.ActualHeight < 200, $"animated expand starts near the mini's height (got {aod.ExpandedFrame.ActualHeight})");
                    step++;
                    clock.Restart();
                    break;
                case 2:
                    if (clock.ElapsedMilliseconds < 600) return;
                    window.UpdateLayout();
                    Check(Math.Abs(aod.ExpandedFrame.ActualHeight - 254) <= 2, $"animated expand settles at 254 (got {aod.ExpandedFrame.ActualHeight})");
                    Check(Math.Abs(aod.ActualHeight - AgyPet.Controls.PodVisualSpec.AodShellHeight) < 0.5, "shell keeps its height after an animated expand");
                    AgyPet.Controls.AodView.AnimationsEnabled = false;
                    module.StopDemo();
                    timer.Stop();
                    window.Close();
                    step = 99;
                    return;
            }
        };

        timer.Start();
        app.Run(window);
        Check(step == 99, $"TodayMini UI sequence completed (stopped at step {step})");
        Console.WriteLine("Calendar Today's events mini UI: 161 × 254 frame, 215 shell that keeps its height, animated expand, 38/54 row heights, 15 high right-aligned Join pill, 24 high Open Calendar button passed; preview saved to obj/aod-calendar-today.png.");
    }

    // Renders the Calendar settings page (with a sample account) to obj/settings-calendar*.png.
    static void RunSettingsPreview()
    {
        var app = CreateTestApp();
        AgyPet.Config.SettingsService.Instance.DeveloperMode = true; // unlocks Calendar
        AgyPet.Config.SettingsService.Instance.UpdateCalendar(c =>
        {
            c.Enabled = true;
            c.Accounts = new() { new AgyPet.Config.CalendarAccountConfig { Id = "acc", Label = "you@example.com" } };
            c.Calendars = new()
            {
                new AgyPet.Config.CalendarSelection { AccountId = "acc", CalendarId = "you@example.com", Name = "Personal", ColorHex = "#D084E7", Enabled = true, IsPrimary = true, Order = 0 },
                new AgyPet.Config.CalendarSelection { AccountId = "acc", CalendarId = "classes", Name = "Classes", ColorHex = "#6CECFA", Enabled = true, Order = 1 },
                new AgyPet.Config.CalendarSelection { AccountId = "acc", CalendarId = "boss", Name = "Manager", ColorHex = "#3F51B5", Enabled = false, FreeBusyOnly = true, Order = 2 }
            };
        });
        AgyPet.Config.SettingsService.Instance.UpdatePomodoro(p => p.Enabled = true);
        var window = new AgyPet.Views.SettingsWindow();
        window.Show();
        // Render each whole page (not just the visible scroll area), on the window's background.
        void Render(string pageName, string elementName, string file)
        {
            window.NavigateTo(pageName);
            window.UpdateLayout();
            var page = (System.Windows.FrameworkElement)window.FindName(elementName);
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)page.ActualWidth + 48, (int)page.ActualHeight + 40, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var visual = new System.Windows.Media.DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(window.Background, null, new System.Windows.Rect(0, 0, page.ActualWidth + 48, page.ActualHeight + 40));
                dc.DrawRectangle(new System.Windows.Media.VisualBrush(page), null, new System.Windows.Rect(24, 20, page.ActualWidth, page.ActualHeight));
            }
            bitmap.Render(visual);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var output = File.Create(file);
            encoder.Save(output);
        }
        Render("calendar", "PageCalendarModule", "obj/settings-calendar.png");
        Render("pomodoro", "PagePomodoroModule", "obj/settings-pomodoro.png");
        Render("modules", "PageModules", "obj/settings-modules.png");
        window.Close();
        Console.WriteLine("Settings previews saved to obj/settings-calendar.png, obj/settings-pomodoro.png and obj/settings-modules.png.");
    }

    static void RunUiPomodoroTest()
    {
        var app = CreateTestApp();
        var module = (AgyPet.Modules.Pomodoro.PomodoroModule)AgyPet.Modules.ModuleRegistry.Get("pomodoro")!;
        string statePath = Path.Combine(Path.GetTempPath(), $"agpod-pomodoro-ui-{Guid.NewGuid():N}.json");
        module.UseServices(new AgyPet.Modules.Pomodoro.PomodoroServices
        {
            StatePath = statePath,
            ShowToast = (_, _, _, _, _) => { },
            RemoveToast = _ => { },
            UseToastRouting = false
        });
        AgyPet.Config.SettingsService.Instance.UpdatePomodoro(p => { p.Enabled = true; p.FocusMinutes = 25; p.BreakMinutes = 5; p.Repeat = 3; });
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        var shell = (System.Windows.Controls.Border)window.FindName("ShellBorder");
        var ag = window.GetCard("antigravity")!;
        var card = window.GetCard("pomodoro")!;
        var kinds = new[]
        {
            AgyPet.Modules.Pomodoro.PomodoroDemoKind.Idle,
            AgyPet.Modules.Pomodoro.PomodoroDemoKind.FocusRunning,
            AgyPet.Modules.Pomodoro.PomodoroDemoKind.FocusPaused,
            AgyPet.Modules.Pomodoro.PomodoroDemoKind.BreakRunning,
            AgyPet.Modules.Pomodoro.PomodoroDemoKind.AwaitingFocus,
            AgyPet.Modules.Pomodoro.PomodoroDemoKind.IdleExpanded,
            AgyPet.Modules.Pomodoro.PomodoroDemoKind.RunningExpanded,
            AgyPet.Modules.Pomodoro.PomodoroDemoKind.MiniFocus
        };

        void Save(string name)
        {
            window.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var backdrop = new System.Windows.Media.DrawingVisual();
            using (var drawing = backdrop.RenderOpen())
                drawing.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9A, 0x9A, 0x9A)), null, new System.Windows.Rect(0, 0, window.Width, window.Height));
            bitmap.Render(backdrop);
            bitmap.Render(window);
            // Crop to the pod, plus the All modules drawer when it's open.
            double left = System.Windows.Controls.Canvas.GetLeft(shell), right = left + shell.Width;
            var drawerView = (System.Windows.FrameworkElement)typeof(AgyPet.MainWindow)
                .GetField("_launcherView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
            if (drawerView.Visibility == System.Windows.Visibility.Visible)
            {
                double dl = System.Windows.Controls.Canvas.GetLeft(drawerView);
                left = Math.Min(left, dl);
                right = Math.Max(right, dl + drawerView.ActualWidth);
            }
            left = Math.Max(0, left - 12);
            var crop = new System.Windows.Int32Rect((int)left, 0, (int)Math.Min(window.Width - left, right - left + 12), (int)Math.Min(window.Height, 240));
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.CroppedBitmap(bitmap, crop)));
            using var file = File.Create("obj/pomodoro-" + name + ".png");
            encoder.Save(file);
        }

        void SaveMini(string name, AgyPet.Modules.Minis.MiniPresentation pres)
        {
            var pill = new System.Windows.Controls.Border
            {
                Height = AgyPet.Controls.PodVisualSpec.MiniHeight,
                CornerRadius = new System.Windows.CornerRadius(10),
                Background = new System.Windows.Media.SolidColorBrush(pres.Surface),
                Padding = new System.Windows.Thickness(6, 0, 8, 0)
            };
            var stack = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = System.Windows.VerticalAlignment.Center };
            var iconPath = new System.Windows.Shapes.Path
            {
                Data = pres.Icon,
                Width = AgyPet.Controls.PodVisualSpec.MiniIconSize,
                Height = AgyPet.Controls.PodVisualSpec.MiniIconSize,
                Stretch = System.Windows.Media.Stretch.Uniform,
                Fill = System.Windows.Media.Brushes.Black,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            var textBlock = new System.Windows.Controls.TextBlock
            {
                Text = pres.Text,
                FontSize = 12,
                FontWeight = System.Windows.FontWeights.SemiBold,
                Foreground = System.Windows.Media.Brushes.Black,
                Margin = new System.Windows.Thickness(4, 0, 0, 0),
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            textBlock.SetResourceReference(System.Windows.Controls.TextBlock.FontFamilyProperty, "Geist");
            stack.Children.Add(iconPath);
            stack.Children.Add(textBlock);
            pill.Child = stack;

            pill.Measure(new System.Windows.Size(200, double.PositiveInfinity));
            pill.Arrange(new System.Windows.Rect(0, 0, pill.DesiredSize.Width, AgyPet.Controls.PodVisualSpec.MiniHeight));
            pill.UpdateLayout();

            int w = (int)Math.Ceiling(pill.DesiredSize.Width);
            int h = (int)Math.Ceiling(AgyPet.Controls.PodVisualSpec.MiniHeight);
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w * 2, h * 2, 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(pill);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            Directory.CreateDirectory("obj");
            using var file = File.Create("obj/pomodoro-" + name + ".png");
            encoder.Save(file);
        }

        T? Find<T>(System.Windows.DependencyObject root, string name) where T : System.Windows.FrameworkElement
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child is T fe && fe.Name == name) return fe;
                if (Find<T>(child, name) is { } found) return found;
            }
            return null;
        }

        int index = -1;
        int drawerPhase = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (clock.Elapsed.TotalSeconds > 8) { timer.Stop(); window.Close(); return; }
            if (clock.Elapsed.TotalSeconds < 0.45 || window.IsAnimating) return;
            if (index >= kinds.Length)
            {
                // All modules drawer: idle Pomodoro opens from the drawer; Play there starts a session.
                var drawer = (AgyPet.Controls.PodLauncherView)typeof(AgyPet.MainWindow)
                    .GetField("_launcherView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
                switch (drawerPhase)
                {
                    case 0:
                        Check(card.Visibility != System.Windows.Visibility.Visible, "idle Pomodoro has no pod card");
                        window.OpenModuleDrawer();
                        window.SelectDrawerModule("pomodoro");
                        drawerPhase = 1; clock.Restart(); return;
                    case 1:
                        var access = drawer.AccessView as AgyPet.Controls.PomodoroCardView;
                        Check(access != null, "drawer opens the Pomodoro view");
                        Check(card.Visibility != System.Windows.Visibility.Visible && !module.IsSessionActive, "opening from the drawer doesn't start anything");
                        Check(Find<System.Windows.Controls.StackPanel>(access!, "TimeCells")!.Children.Count == 5, "drawer view shows the time");
                        Save("Drawer");
                        var play = Find<System.Windows.Controls.Button>(access!, "PlayButton")!;
                        play.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, play));
                        drawerPhase = 2; clock.Restart(); return;
                    case 2:
                        Check(module.IsSessionActive && module.State.Running, "Play in the drawer starts a session");
                        Check(card.Visibility == System.Windows.Visibility.Visible && card.Width == 100, "the active session's card appears in the pod");
                        module.StopSession();
                        drawerPhase = 3; clock.Restart(); return;
                    case 3:
                        Check(card.Visibility != System.Windows.Visibility.Visible, "stopping hides the pod card again");
                        timer.Stop(); window.Close(); index = int.MaxValue; return;
                }
                return;
            }
            if (index >= 0)
            {
                var kind = kinds[index];
                if (kind == AgyPet.Modules.Pomodoro.PomodoroDemoKind.MiniFocus)
                {
                    var mini = module.Mini;
                    var pres = mini.MiniPresentation;
                    Check(pres.Visible, "MiniFocus: mini is visible");
                    Check(pres.Surface == AgyPet.Controls.PodVisualSpec.PodOrange, "MiniFocus: surface is PodOrange");
                    Check(pres.Icon == AgyPet.Controls.MaterialSymbols.Nutrition, "MiniFocus: icon is Nutrition");
                    Check(pres.Text == "Focus 25min", "MiniFocus: text is Focus 25min");
                    SaveMini(kind.ToString(), pres);
                }
                else
                {
                    var view = (AgyPet.Controls.PomodoroCardView)card.ActiveView;
                    bool expanded = kind is AgyPet.Modules.Pomodoro.PomodoroDemoKind.IdleExpanded or AgyPet.Modules.Pomodoro.PomodoroDemoKind.RunningExpanded;
                    bool active = kind is not (AgyPet.Modules.Pomodoro.PomodoroDemoKind.Idle or AgyPet.Modules.Pomodoro.PomodoroDemoKind.IdleExpanded);
                    Check(card.Width == 100, $"{kind}: Pomodoro uses the Small preset (got {card.Width})");
                    Check(shell.Width == ag.Width + 3 + 100 + 6, $"{kind}: side by side with Antigravity (shell {shell.Width})");
                    Check(expanded ? card.Height > 120 : card.Height == 40, $"{kind}: height {card.Height}");

                    // Play button 24x24 single path check
                    var playGlyph = Find<System.Windows.Shapes.Path>(view, "PlayGlyph")!;
                    Check(playGlyph.Width == 24 && playGlyph.Height == 24, $"{kind}: PlayGlyph is 24x24");
                    bool runningPhase = kind is AgyPet.Modules.Pomodoro.PomodoroDemoKind.FocusRunning or AgyPet.Modules.Pomodoro.PomodoroDemoKind.BreakRunning or AgyPet.Modules.Pomodoro.PomodoroDemoKind.RunningExpanded;
                    Check(playGlyph.Data == (runningPhase ? AgyPet.Controls.MaterialSymbols.PauseCircle : AgyPet.Controls.MaterialSymbols.PlayCircle), $"{kind}: glyph matches state");

                    var cells = Find<System.Windows.Controls.StackPanel>(view, "TimeCells")!;
                    Check(cells.ActualWidth <= AgyPet.Controls.PomodoroCardView.TimeColumnWidth + 0.5, $"{kind}: time fits 52 DIP (got {cells.ActualWidth})");
                    Check(view.TimeFontSize >= 14, $"{kind}: time font {view.TimeFontSize}");
                    var lines = Find<System.Windows.Controls.Grid>(view, "CycleLines")!;
                    var bars = lines.Children.OfType<System.Windows.Controls.Border>().ToList();
                    Check(bars.Count == 3, $"{kind}: one line per cycle");
                    int current = kind switch
                    {
                        AgyPet.Modules.Pomodoro.PomodoroDemoKind.FocusRunning or AgyPet.Modules.Pomodoro.PomodoroDemoKind.FocusPaused
                            or AgyPet.Modules.Pomodoro.PomodoroDemoKind.AwaitingFocus or AgyPet.Modules.Pomodoro.PomodoroDemoKind.RunningExpanded => 2,
                        _ => 1
                    };
                    for (int i = 0; i < bars.Count; i++)
                        Check(bars[i].Height == (i == current - 1 ? AgyPet.Controls.PomodoroCardView.CurrentLine : AgyPet.Controls.PomodoroCardView.ThinLine), $"{kind}: line {i + 1} thickness");

                    var fill = Find<System.Windows.Controls.Border>(view, "Fill")!;
                    if (kind is AgyPet.Modules.Pomodoro.PomodoroDemoKind.FocusRunning or AgyPet.Modules.Pomodoro.PomodoroDemoKind.FocusPaused)
                    {
                        double expected = AgyPet.Controls.PomodoroCardView.SolidEnd(0.648, 100) + AgyPet.Controls.PomodoroCardView.FadeWidth;
                        var g = (System.Windows.Media.LinearGradientBrush)fill.Background;
                        Check(Math.Abs(fill.Width - expected) < 0.6 && g.GradientStops[0].Color == AgyPet.Modules.Pomodoro.PomodoroModule.FocusColor && g.GradientStops[^1].Color.A == 0,
                            $"{kind}: orange fill ≈ 65% fading out (got {fill.Width}, want {expected:0.0})");
                    }
                    if (kind is AgyPet.Modules.Pomodoro.PomodoroDemoKind.BreakRunning)
                        Check(((System.Windows.Media.LinearGradientBrush)fill.Background).GradientStops[0].Color == AgyPet.Modules.Pomodoro.PomodoroModule.BreakColor && fill.Visibility == System.Windows.Visibility.Visible, $"{kind}: green fill");
                    if (kind is AgyPet.Modules.Pomodoro.PomodoroDemoKind.Idle or AgyPet.Modules.Pomodoro.PomodoroDemoKind.AwaitingFocus)
                        Check(fill.Visibility != System.Windows.Visibility.Visible, $"{kind}: no fill");

                    if (expanded)
                    {
                        var stop = Find<System.Windows.Controls.Button>(view, "StopButton")!;
                        var plus = Find<System.Windows.Controls.Primitives.RepeatButton>(view, "FocusPlus")!;
                        var full = Find<System.Windows.Controls.Button>(view, "FullscreenButton")!;
                        Check(stop.IsVisible == active && full.IsVisible == active, $"{kind}: Stop and Full screen only while active");
                        Check(plus.IsEnabled == !active, $"{kind}: steppers locked while active");
                        var plusGlyph = (System.Windows.Shapes.Path)plus.Content;
                        Check(plusGlyph.Data == AgyPet.Controls.MaterialSymbols.Add, "Stepper plus is rounded Add");
                        var minus = Find<System.Windows.Controls.Primitives.RepeatButton>(view, "FocusMinus")!;
                        var minusGlyph = (System.Windows.Shapes.Path)minus.Content;
                        Check(minusGlyph.Data == AgyPet.Controls.MaterialSymbols.Remove, "Stepper minus is rounded Remove");
                        foreach (var name in new[] { "FocusPlus", "RepeatMinus", "StopButton" })
                        {
                            var el = Find<System.Windows.FrameworkElement>(view, name)!;
                            if (el.Visibility != System.Windows.Visibility.Visible) continue;
                            var b = el.TransformToAncestor(card).TransformBounds(new System.Windows.Rect(el.RenderSize));
                            Check(b.Left >= 7.5 && b.Right <= 92.5 && b.Bottom <= card.Height - 7.5, $"{kind}: {name} inside the card padding ({b})");
                        }
                    }
                    Save(kind.ToString());
                }
            }
            index++;
            if (index == kinds.Length)
            {
                module.StopDemo();
                clock.Restart();
                return;
            }
            module.ShowDemo(kinds[index]);
            clock.Restart();
        };
        try
        {
            module.Start();
            timer.Start();
            app.Run(window);
        }
        finally
        {
            module.Stop();
            AgyPet.Config.SettingsService.Instance.UpdatePomodoro(p => p.Enabled = false);
            if (File.Exists(statePath)) File.Delete(statePath);
        }
        Check(index == int.MaxValue, $"Pomodoro UI test completed (stopped at {index}, drawer phase {drawerPhase})");
        Console.WriteLine("Pomodoro card: S geometry beside Antigravity, fitted time, cycle lines, fills, expanded steppers, locking and All modules drawer start passed; previews saved to obj/pomodoro-*.png.");
    }

    static void RunSettingsMemoryTest()
    {
        var app = new System.Windows.Application();
        var xaml = System.Xml.Linq.XDocument.Load("App.xaml");
        var resources = xaml.Root!.Elements().Single();
        resources.Name = System.Xml.Linq.XName.Get("ResourceDictionary", "http://schemas.microsoft.com/winfx/2006/xaml/presentation");
        resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml");
        resources.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "controls", "clr-namespace:AgyPet.Controls;assembly=AgyPet");
        app.Resources = (System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(resources.ToString()
            .Replace("pack://application:,,,/Assets/", "pack://application:,,,/AgyPet;component/Assets/"));
        
        var window = new AgyPet.MainWindow();
        const System.Reflection.BindingFlags privateInstance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var loaded = (System.Windows.RoutedEventHandler)typeof(AgyPet.MainWindow).GetMethod("MainWindow_Loaded", privateInstance)!.CreateDelegate(typeof(System.Windows.RoutedEventHandler), window);
        var closing = (System.ComponentModel.CancelEventHandler)typeof(AgyPet.MainWindow).GetMethod("MainWindow_Closing", privateInstance)!.CreateDelegate(typeof(System.ComponentModel.CancelEventHandler), window);
        window.Loaded -= loaded;
        window.Closing -= closing;

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long memBaselineGC = GC.GetTotalMemory(true);
        long memBaselineWS = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;

        window.OpenClassicSettingsWindow();
        var settingsField = typeof(AgyPet.MainWindow).GetField("_settingsWindow", privateInstance)!;
        var settingsWin = (AgyPet.Views.SettingsWindow)settingsField.GetValue(window)!;
        settingsWin.UpdateLayout();

        // Navigate through all pages to load all page views
        settingsWin.NavigateTo("General");
        settingsWin.UpdateLayout();
        settingsWin.NavigateTo("Appearance");
        settingsWin.UpdateLayout();
        settingsWin.NavigateTo("Modules");
        settingsWin.UpdateLayout();
        settingsWin.NavigateTo("Antigravity");
        settingsWin.UpdateLayout();
        settingsWin.NavigateTo("Calendar");
        settingsWin.UpdateLayout();
        settingsWin.NavigateTo("Pomodoro");
        settingsWin.UpdateLayout();
        settingsWin.NavigateTo("Demo");
        settingsWin.UpdateLayout();
        settingsWin.NavigateTo("About");
        settingsWin.UpdateLayout();

        long memOpenGC = GC.GetTotalMemory(false);
        long memOpenWS = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;

        settingsWin.Close();
        Check(settingsField.GetValue(window) == null, "Settings window reference released on close");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long memClosedGC = GC.GetTotalMemory(true);
        long memClosedWS = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64;

        Console.WriteLine($"SETTINGS_MEMORY_REPORT:");
        Console.WriteLine($"Baseline (pod only): GC={memBaselineGC / 1024.0 / 1024.0:F2} MB, WorkingSet={memBaselineWS / 1024.0 / 1024.0:F2} MB");
        Console.WriteLine($"Settings Window Open (all 6 pages navigated): GC={memOpenGC / 1024.0 / 1024.0:F2} MB, WorkingSet={memOpenWS / 1024.0 / 1024.0:F2} MB (Diff: +{(memOpenGC - memBaselineGC) / 1024.0 / 1024.0:F2} MB GC, +{(memOpenWS - memBaselineWS) / 1024.0 / 1024.0:F2} MB WS)");
        Console.WriteLine($"Settings Window Closed: GC={memClosedGC / 1024.0 / 1024.0:F2} MB, WorkingSet={memClosedWS / 1024.0 / 1024.0:F2} MB (Diff from open: {(memClosedGC - memOpenGC) / 1024.0 / 1024.0:F2} MB GC, {(memClosedWS - memOpenWS) / 1024.0 / 1024.0:F2} MB WS)");
        window.Close();
    }

    static void GenerateAppIcon(string outputPath)
    {
        int[] sizes = [256, 128, 64, 48, 32, 16];
        var pngStreams = new List<byte[]>();

        foreach (int size in sizes)
        {
            var dv = new System.Windows.Media.DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                // Background rounded rectangle
                double radius = size * (200.0 / 720.0);
                dc.DrawRoundedRectangle(System.Windows.Media.Brushes.Black, null, new System.Windows.Rect(0, 0, size, size), radius, radius);

                // Scale geometry from 720x720 canvas
                double scale = size / 720.0;
                dc.PushTransform(new System.Windows.Media.ScaleTransform(scale, scale));

                var gradient = new System.Windows.Media.RadialGradientBrush
                {
                    Center = new System.Windows.Point(59.5046 / 720.0, 360.0 / 720.0),
                    GradientOrigin = new System.Windows.Point(59.5046 / 720.0, 360.0 / 720.0),
                    RadiusX = 600.991 / 720.0,
                    RadiusY = 658.34 / 720.0
                };
                gradient.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromRgb(0xC4, 0xC4, 0xC4), 0.476));
                gradient.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Colors.White, 0.644));

                var g1 = System.Windows.Media.Geometry.Parse("M457.281,86 C494.95,86 529.758,106.101 548.592,138.731 L645.874,307.269 C664.709,339.899 664.709,380.101 645.874,412.731 L548.592,581.269 C529.758,613.899 494.95,634 457.281,634 H262.719 C225.05,634 190.242,613.899 171.408,581.269 L74.1258,412.731 C55.2914,380.101 55.2914,339.899 74.1258,307.269 L171.408,138.731 C190.242,106.101 225.05,86 262.719,86 H457.281 Z M228.204,228.172 C155.415,228.172 96.4076,287.193 96.4076,360 C96.4076,432.807 155.415,491.828 228.204,491.828 H491.796 C564.585,491.828 623.592,432.807 623.592,360 C623.592,287.193 564.585,228.172 491.796,228.172 H228.204 Z");
                dc.DrawGeometry(gradient, null, g1);

                var g2 = System.Windows.Media.Geometry.Parse("M333.641,360 C333.641,301.755 286.435,254.537 228.204,254.537 C169.973,254.537 122.767,301.755 122.767,360 C122.767,418.245 169.973,465.463 228.204,465.463 C286.435,465.463 333.641,418.245 333.641,360 Z");
                dc.DrawGeometry(gradient, null, g2);

                dc.Pop();
            }

            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            rtb.Render(dv);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            pngStreams.Add(ms.ToArray());
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        using var fs = File.Create(outputPath);
        using var bw = new BinaryWriter(fs);

        // ICO header
        bw.Write((ushort)0);
        bw.Write((ushort)1);
        bw.Write((ushort)sizes.Length);

        int offset = 6 + (16 * sizes.Length);
        for (int i = 0; i < sizes.Length; i++)
        {
            int size = sizes[i];
            byte[] pngData = pngStreams[i];
            bw.Write((byte)(size == 256 ? 0 : size));
            bw.Write((byte)(size == 256 ? 0 : size));
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)pngData.Length);
            bw.Write((uint)offset);
            offset += pngData.Length;
        }

        foreach (var png in pngStreams)
        {
            bw.Write(png);
        }
        Console.WriteLine($"Generated ICO with {sizes.Length} sizes at {outputPath} ({fs.Length} bytes)");
    }
}

