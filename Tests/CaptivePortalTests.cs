using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules;
using AgyPet.Modules.CaptivePortal;
using AgyPet.Utils;
using Windows.Networking.Connectivity;

static class CaptivePortalTests
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception("CaptivePortal: " + message);
    }

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    public static void Run()
    {
        Rules();
        Probe();
        Tracker();
        Module();
        Console.WriteLine("CaptivePortal: URL rules, probe (responses, redirects, capped body, fallback), tracker (transitions, retries, post-click probes, hide memory, sequence safety) and module lifecycle/presentation/privacy/drawer tests passed.");
    }

    private static void Rules()
    {
        var baseUri = PortalUrlRules.ProbeUri;

        // Scheme validation
        Check(!PortalUrlRules.TrySanitize("file:///C:/passwords.txt", baseUri, out _), "Reject file scheme");
        Check(!PortalUrlRules.TrySanitize("javascript:alert(1)", baseUri, out _), "Reject javascript scheme");
        Check(!PortalUrlRules.TrySanitize("data:text/html,test", baseUri, out _), "Reject data scheme");
        Check(!PortalUrlRules.TrySanitize("ftp://ftp.example.com", baseUri, out _), "Reject ftp scheme");
        Check(!PortalUrlRules.TrySanitize(@"\\evil\share\test", baseUri, out _), "Reject UNC");
        Check(!PortalUrlRules.TrySanitize("http://user:pass@example.com/login", baseUri, out _), "Reject user-info");
        Check(!PortalUrlRules.TrySanitize("", baseUri, out _), "Reject empty");
        Check(!PortalUrlRules.TrySanitize(new string('a', 2049), baseUri, out _), "Reject over 2048 chars");

        // Valid schemes
        Check(PortalUrlRules.TrySanitize("http://gateway.kiet.edu/login", baseUri, out var httpUri) &&
              httpUri.AbsoluteUri == "http://gateway.kiet.edu/login", "Accept valid http");
        Check(PortalUrlRules.TrySanitize("https://gateway.kiet.edu/login?id=123", baseUri, out var httpsUri) &&
              httpsUri.AbsoluteUri == "https://gateway.kiet.edu/login?id=123", "Accept valid https with query");

        // Relative URL resolution
        Check(PortalUrlRules.TrySanitize("/portal/auth.html", baseUri, out var relUri) &&
              relUri.AbsoluteUri == "http://www.msftconnecttest.com/portal/auth.html", "Resolve relative URL");

        // Display host formatting
        Check(PortalUrlRules.GetDisplayHost(new Uri("http://gateway.kiet.edu/login")) == "gateway.kiet.edu", "Plain ASCII host");
        Check(PortalUrlRules.GetDisplayHost(new Uri("http://10.10.0.1:8080/portal")) == "10.10.0.1", "IP host");
        Check(PortalUrlRules.GetDisplayHost(PortalUrlRules.FallbackUri) == "Windows sign-in page", "Fallback host");
        Check(PortalUrlRules.GetDisplayHost(new Uri("http://www.msftconnecttest.com/redirect")) == "Windows sign-in page", "Connecttest redirect host");

        // Unicode IDN host should return punycode (DnsSafeHost)
        var unicodeUri = new Uri("http://bücher.de/login");
        string displayHost = PortalUrlRules.GetDisplayHost(unicodeUri);
        Check(displayHost.StartsWith("xn--"), "Unicode IDN host converted to punycode");
    }

    private static void Probe()
    {
        // 1. 200 OK with "Microsoft Connect Test" -> Online
        var onlineHandler = new FakeHttpMessageHandler((req, ct) =>
        {
            var res = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("Microsoft Connect Test")
            };
            return Task.FromResult(res);
        });
        using (var probe = new PortalProbe(onlineHandler))
        {
            var result = probe.ProbeAsync().GetAwaiter().GetResult();
            Check(result.Status == ProbeStatus.Online, "200 with Microsoft Connect Test is Online");
        }

        // 2. 302 Redirect with valid Location -> Portal
        var redirectHandler = new FakeHttpMessageHandler((req, ct) =>
        {
            var res = new HttpResponseMessage(HttpStatusCode.Found);
            res.Headers.Location = new Uri("http://10.10.0.1/portal");
            return Task.FromResult(res);
        });
        using (var probe = new PortalProbe(redirectHandler))
        {
            var result = probe.ProbeAsync().GetAwaiter().GetResult();
            Check(result.Status == ProbeStatus.Portal && result.PortalUrl.AbsoluteUri == "http://10.10.0.1/portal", "302 redirect with Location");
        }

        // 3. 307 Redirect with relative Location -> Resolved Portal
        var relRedirectHandler = new FakeHttpMessageHandler((req, ct) =>
        {
            var res = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
            res.Headers.Location = new Uri("/auth/signin", UriKind.Relative);
            return Task.FromResult(res);
        });
        using (var probe = new PortalProbe(relRedirectHandler))
        {
            var result = probe.ProbeAsync().GetAwaiter().GetResult();
            Check(result.Status == ProbeStatus.Portal && result.PortalUrl.AbsolutePath == "/auth/signin", "307 redirect with relative Location");
        }

        // 4. 511 Network Authentication Required -> Fallback
        var authRequiredHandler = new FakeHttpMessageHandler((req, ct) =>
        {
            var res = new HttpResponseMessage((HttpStatusCode)511);
            return Task.FromResult(res);
        });
        using (var probe = new PortalProbe(authRequiredHandler))
        {
            var result = probe.ProbeAsync().GetAwaiter().GetResult();
            Check(result.Status == ProbeStatus.Fallback, "511 status is Fallback");
        }

        // 5. 200 with HTML login page body -> Fallback
        var htmlHandler = new FakeHttpMessageHandler((req, ct) =>
        {
            var res = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html><body>Please login</body></html>")
            };
            return Task.FromResult(res);
        });
        using (var probe = new PortalProbe(htmlHandler))
        {
            var result = probe.ProbeAsync().GetAwaiter().GetResult();
            Check(result.Status == ProbeStatus.Fallback, "200 with HTML body is Fallback");
        }

        // 6. Network failure / Exception -> Fallback
        var errorHandler = new FakeHttpMessageHandler((req, ct) =>
        {
            throw new HttpRequestException("Connection refused");
        });
        using (var probe = new PortalProbe(errorHandler))
        {
            var result = probe.ProbeAsync().GetAwaiter().GetResult();
            Check(result.Status == ProbeStatus.Fallback, "HttpRequestException produces Fallback");
        }

        // 7. Large body capped at 4KB without hanging
        var largeBodyHandler = new FakeHttpMessageHandler((req, ct) =>
        {
            var res = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[1024 * 1024]) // 1 MB
            };
            return Task.FromResult(res);
        });
        using (var probe = new PortalProbe(largeBodyHandler))
        {
            var result = probe.ProbeAsync().GetAwaiter().GetResult();
            Check(result.Status == ProbeStatus.Fallback, "Large body capped and classified as Fallback");
        }
    }

    private static void Tracker()
    {
        var tracker = new PortalTracker();
        Check(tracker.State == PortalState.Online, "Initial state Online");
        Check(tracker.NextTick(S(0)) == null, "Idle has no timer");
        Check(!tracker.ConsumeProbeDue(), "No initial probe due");

        // 1. Constrained network detected
        var net1 = new NetworkSnapshot(NetworkConnectivityLevel.ConstrainedInternetAccess, "net-1", "KIET", true);
        tracker.Network(net1, S(0));
        Check(tracker.State == PortalState.FindingPortal, "Enters FindingPortal");
        Check(tracker.ConsumeProbeDue(), "Probe due on Constrained");
        int seq1 = tracker.Sequence;

        // 2. Probe returns Portal URL
        tracker.ProbeResult(PortalProbeResult.Portal(new Uri("http://gateway.kiet.edu/login")), seq1, S(1));
        Check(tracker.State == PortalState.SignInNeeded, "Enters SignInNeeded after portal probe");
        Check(tracker.DisplayHost == "gateway.kiet.edu", "Display host set");
        Check(tracker.NetworkName == "KIET", "Network name set");
        Check(tracker.NextTick(S(1)) == null, "Idle in SignInNeeded has no timer");

        // 3. User clicks Sign In
        tracker.SignInClicked(S(2));
        Check(tracker.State == PortalState.SigningIn, "Enters SigningIn");
        Check(tracker.NextTick(S(2)) == S(12), "Next tick is post-click probe at 10s");

        // 4. Tick at 10s triggers post-click probe
        tracker.Tick(S(12));
        Check(tracker.ConsumeProbeDue(), "Post-click probe due at 10s");
        Check(tracker.NextTick(S(12)) == S(32), "Next tick is second post-click probe at 30s");

        // 5. Windows reports InternetAccess on the same network -> Connected flash (3s)
        var net1Online = new NetworkSnapshot(NetworkConnectivityLevel.InternetAccess, "net-1", "KIET", true);
        tracker.Network(net1Online, S(15));
        Check(tracker.State == PortalState.Connected, "Enters Connected on InternetAccess");
        Check(tracker.NextTick(S(15)) == S(18), "Flash duration is 3 seconds");

        // 6. Flash ends after 3s -> Online
        tracker.Tick(S(18));
        Check(tracker.State == PortalState.Online, "Enters Online after flash ends");
        Check(tracker.NextTick(S(18)) == null, "Timer stopped when Online");

        // 7. Signing-in 2-minute timeout
        tracker.Network(net1, S(20));
        tracker.ProbeResult(PortalProbeResult.Portal(new Uri("http://gateway.kiet.edu/login")), tracker.Sequence, S(21));
        tracker.SignInClicked(S(22));
        Check(tracker.State == PortalState.SigningIn, "SigningIn again");
        // Advance past 2 minutes without online
        tracker.Tick(S(22 + 120));
        Check(tracker.State == PortalState.SignInNeeded, "Reverts to SignInNeeded after 2 min timeout");

        // 8. Probe retries on Fallback
        var net2 = new NetworkSnapshot(NetworkConnectivityLevel.ConstrainedInternetAccess, "net-2", "Hotel", false);
        tracker.Network(net2, S(200));
        Check(tracker.State == PortalState.FindingPortal, "FindingPortal for net-2");
        int seq2 = tracker.Sequence;
        // Probe 1 fails
        tracker.ProbeResult(PortalProbeResult.Fallback(), seq2, S(201));
        Check(tracker.State == PortalState.FindingPortal, "Still finding, retry 1 scheduled");
        Check(tracker.NextTick(S(201)) == S(205), "Retry 1 at 5s");
        tracker.Tick(S(205));
        Check(tracker.ConsumeProbeDue(), "Retry 1 probe due");

        // Probe 2 fails
        tracker.ProbeResult(PortalProbeResult.Fallback(), seq2, S(206));
        Check(tracker.NextTick(S(206)) == S(215), "Retry 2 at 15s from detection");
        tracker.Tick(S(215));
        Check(tracker.ConsumeProbeDue(), "Retry 2 probe due");

        // Probe 3 fails -> settles on Fallback
        tracker.ProbeResult(PortalProbeResult.Fallback(), seq2, S(216));
        Check(tracker.State == PortalState.SignInNeeded, "Settles on SignInNeeded with Fallback URL");
        Check(tracker.DisplayHost == "Windows sign-in page", "Fallback display host");
        Check(tracker.NextTick(S(216)) == null, "No more retries, timer idle");

        // 9. Hide functionality
        tracker.Hide(S(220));
        Check(tracker.State == PortalState.HiddenByUser, "HiddenByUser");
        Check(tracker.NextTick(S(220)) == null, "No timer when hidden");

        // Network re-announcement with same profile ID stays hidden
        tracker.Network(net2, S(225));
        Check(tracker.State == PortalState.HiddenByUser, "Stays hidden on same profile");

        // Disconnecting clears hidden memory
        var disconnected = new NetworkSnapshot(NetworkConnectivityLevel.None, "", "Network", false);
        tracker.Network(disconnected, S(230));
        Check(tracker.State == PortalState.Online, "Online/hidden when disconnected");

        // Reconnect to net2 now shows FindingPortal (not hidden)
        tracker.Network(net2, S(235));
        Check(tracker.State == PortalState.FindingPortal, "Not hidden after disconnect");

        // Hide again, then resume from sleep clears hidden memory
        tracker.Hide(S(240));
        Check(tracker.State == PortalState.HiddenByUser, "Hidden again");
        tracker.Resumed(S(250));
        Check(tracker.State == PortalState.FindingPortal, "Resume clears hidden state and re-probes");

        // 10. Moving to a different network skips flash
        tracker.ProbeResult(PortalProbeResult.Portal(new Uri("http://gateway.kiet.edu/login")), tracker.Sequence, S(251));
        Check(tracker.State == PortalState.SignInNeeded, "SignInNeeded");
        var net3Online = new NetworkSnapshot(NetworkConnectivityLevel.InternetAccess, "net-3", "Home-WiFi", true);
        tracker.Network(net3Online, S(252));
        Check(tracker.State == PortalState.Online, "Different network skips Connected flash");

        // 11. Stale probe result dropped
        tracker.Network(net1, S(260));
        int staleSeq = tracker.Sequence;
        tracker.Network(net2, S(261)); // rapid change
        tracker.ProbeResult(PortalProbeResult.Portal(new Uri("http://stale.com")), staleSeq, S(262));
        Check(tracker.DisplayHost != "stale.com", "Stale sequence dropped");

        // 12. Probe returns Online when Windows reported Constrained
        tracker.ProbeResult(PortalProbeResult.Online(), tracker.Sequence, S(263));
        Check(tracker.State == PortalState.Online, "Online probe result hides card");
    }

    private static void RunDispatcher(Func<Task> body)
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var frame = new DispatcherFrame();
        Exception? error = null;
        dispatcher.BeginInvoke(async () =>
        {
            try { await body(); }
            catch (Exception ex) { error = ex; }
            finally { frame.Continue = false; }
        });
        Dispatcher.PushFrame(frame);
        SynchronizationContext.SetSynchronizationContext(previous);
        if (error != null) throw error;
    }

    private static void Module() => RunDispatcher(async () =>
    {
        string? openedUri = null;
        bool disconnectCalled = false;
        var fakeServices = new CaptivePortalServices
        {
            Clock = () => S(100),
            ReadNetwork = () => new NetworkSnapshot(NetworkConnectivityLevel.ConstrainedInternetAccess, "kiet-id", "KIET", true),
            Probe = ct => Task.FromResult(PortalProbeResult.Portal(new Uri("http://gateway.kiet.edu/login"))),
            OpenUri = uri => openedUri = uri,
            Disconnect = () => { disconnectCalled = true; return true; },
            UseSystemEvents = false,
            UseNetworkEvents = false
        };

        var module = new CaptivePortalModule(fakeServices);
        Check(module.Id == "captiveportal", "Module id is captiveportal");
        Check(module.NormalSize == NormalPodSize.Medium, "Medium width (150 DIP)");
        Check(CaptivePortalModule.Surface == PodVisualSpec.Canary, "Surface is Canary");
        Check(CaptivePortalModule.ConnectedSurface == PodVisualSpec.Malachite, "ConnectedSurface is Malachite");

        module.Start();
        module.IsEnabled = true;

        async Task Wait(Func<bool> predicate)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!predicate())
            {
                if (sw.Elapsed.TotalSeconds > 5) throw new Exception("CaptivePortal module test timeout");
                await Task.Delay(20);
            }
        }

        await Wait(() => module.CurrentState == PortalState.SignInNeeded);

        Check(module.CurrentState == PortalState.SignInNeeded, "Module is in SignInNeeded");
        Check(module.Presentation.Visibility == CardVisibility.Normal, "Normal card visibility");
        Check(module.Presentation.CardColor == CaptivePortalModule.Surface, "Canary surface color");

        // Hover expands card
        module.SetHovered(true);
        Check(module.Presentation.Visibility == CardVisibility.Expanded, "Expanded when hovered");
        Check(module.HoldsPointerCriticalUi, "HoldsPointerCriticalUi when expanded");
        module.SetHovered(false);
        Check(module.Presentation.Visibility == CardVisibility.Normal, "Back to Normal");

        // Card click opens URL and enters SigningIn
        openedUri = null;
        module.OnCardClicked();
        Check(openedUri == "http://gateway.kiet.edu/login", "Card click opens portal URL");
        Check(module.CurrentState == PortalState.SigningIn, "Enters SigningIn after click");

        // Drawer access
        var accessView = module.CreateAccessView();
        module.ApplyAccessContent(accessView, false);
        Check(accessView is ModuleAccessView, "Drawer access view created");

        // Demo states
        module.ShowDemo(CaptivePortalDemoKind.Connected);
        Check(module.CurrentState == PortalState.Connected, "Demo Connected state");
        Check(module.Presentation.CardColor == CaptivePortalModule.ConnectedSurface, "Demo Connected uses green surface");
        module.StopDemo();

        // Disconnect behavior: Wi-Fi calls Disconnect service and hides
        disconnectCalled = false;
        module.OnNetworkSnapshot(new NetworkSnapshot(NetworkConnectivityLevel.ConstrainedInternetAccess, "kiet-id", "KIET", true));
        module.Evaluate();
        module.Disconnect();
        Check(disconnectCalled, "Wi-Fi disconnect calls Disconnect service");
        Check(module.Presentation.Visibility == CardVisibility.Hidden, "Disconnect hides card");

        // Disconnect behavior: Ethernet does NOT call Disconnect service, only hides
        disconnectCalled = false;
        module.OnNetworkSnapshot(new NetworkSnapshot(NetworkConnectivityLevel.ConstrainedInternetAccess, "eth-id", "Ethernet", false));
        module.Evaluate();
        module.Disconnect();
        Check(!disconnectCalled, "Ethernet disconnect does not call Disconnect service");
        Check(module.Presentation.Visibility == CardVisibility.Hidden, "Ethernet hides card");

        // Mini tests
        var mini = module.Mini;
        Check(mini.MiniId == "captiveportal.wifi", "Mini ID is captiveportal.wifi");
        Check(mini.MiniName == "Wi-Fi", "Mini Name is Wi-Fi");
        Check(!mini.IsExpandable, "Wi-Fi mini is not expandable");
        Check(mini.DefaultEnabled, "Wi-Fi mini is enabled by default");

        // Mini: Connected state
        module.OnNetworkSnapshot(new NetworkSnapshot(NetworkConnectivityLevel.InternetAccess, "kiet-id", "KIET", true));
        module.Evaluate();
        var presConnected = mini.MiniPresentation;
        Check(presConnected.Visible, "Connected mini is visible");
        Check(presConnected.Surface == PodVisualSpec.Malachite, "Connected mini surface is Malachite");
        Check(presConnected.Icon == MaterialSymbols.WifiLock, "Connected mini icon is WifiLock");
        Check(presConnected.Text == "KIET", "Connected mini text is network name");

        // Mini: Click when connected opens ms-availablenetworks:
        openedUri = null;
        mini.OnMiniClicked();
        Check(openedUri == "ms-availablenetworks:", "Connected click opens ms-availablenetworks:");

        // Mini: Privacy mode displays "Connected" when connected
        SettingsService.Instance.UpdateCalendar(c => c.PrivacyMode = true);
        try
        {
            Check(mini.MiniPresentation.Text == "Connected", "Privacy mode mini text is Connected");
        }
        finally
        {
            SettingsService.Instance.UpdateCalendar(c => c.PrivacyMode = false);
        }

        // Mini: Not connected state with portal URL
        module.OnNetworkSnapshot(new NetworkSnapshot(NetworkConnectivityLevel.ConstrainedInternetAccess, "kiet-id", "KIET", true));
        module.Evaluate();
        await Wait(() => module.CurrentState == PortalState.SignInNeeded);
        var presNotConnected = mini.MiniPresentation;
        Check(presNotConnected.Visible, "Not connected mini is visible");
        Check(presNotConnected.Surface == PodVisualSpec.Canary, "Not connected mini surface is Canary");
        Check(presNotConnected.Icon == MaterialSymbols.WifiAlert, "Not connected mini icon is WifiAlert");
        Check(presNotConnected.Text == "Not connected", "Not connected mini text is Not connected");

        // Mini: Click when portal is known opens portal URL
        openedUri = null;
        mini.OnMiniClicked();
        Check(openedUri == "http://gateway.kiet.edu/login", "Not connected with portal click opens portal URL");

        // Mini: Not connected state without portal URL
        module.OnNetworkSnapshot(new NetworkSnapshot(NetworkConnectivityLevel.None, "", "Network", false));
        module.Evaluate();
        openedUri = null;
        mini.OnMiniClicked();
        Check(openedUri == "ms-availablenetworks:", "Not connected without portal click opens ms-availablenetworks:");

        // Disabling module hides card & mini
        module.IsEnabled = false;
        Check(module.Presentation.Visibility == CardVisibility.Hidden, "Hidden when disabled");
        Check(!mini.MiniPresentation.Visible, "Mini hidden when module disabled");

        module.Stop();
    });

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
        public FakeHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => _send = send;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _send(request, cancellationToken);
    }
}
