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
using AgyPet.Modules.SystemMod;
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
        Console.WriteLine("CaptivePortal: URL rules, probe (responses, redirects, capped body, fallback), tracker (transitions, retries, post-click probes, hide memory, sequence safety) and its place in System (once per network, signing in, buttons, locked, opening by itself, switched off, pill, drawer, privacy) tests passed.");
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
        const NetworkConnectivityLevel Held = NetworkConnectivityLevel.ConstrainedInternetAccess, Online = NetworkConnectivityLevel.InternetAccess, None = NetworkConnectivityLevel.None;
        var settings = SettingsService.Instance;
        settings.UpdateSystemMod(s => { s.Enabled = true; s.WifiSignIn = true; s.OpenSignInPage = false; });
        var opened = new System.Collections.Generic.List<string>();
        int disconnects = 0, probes = 0;
        var now = S(100);
        bool locked = false;
        var module = new SystemModule(
            new SystemServices { Clock = () => now, ReadBattery = () => new(false, 0, false, false, null, null), ReadAirplane = () => false, IsLocked = () => locked, IsGame = () => false,
                Pointer = () => default, OpenUri = opened.Add, UseSystemEvents = false },
            new CaptivePortalServices
            {
                Clock = () => now,
                ReadNetwork = () => new NetworkSnapshot(Held, "KIET-id", "KIET", true),
                Probe = _ => { probes++; return Task.FromResult(PortalProbeResult.Portal(new Uri("http://gateway.kiet.edu/login"))); },
                OpenUri = opened.Add,
                Disconnect = () => { disconnects++; return true; },
                UseSystemEvents = false,
                UseNetworkEvents = false
            });
        var wifi = module.Wifi;
        void Join(NetworkConnectivityLevel level, string name = "KIET", bool wlan = true) => wifi.OnNetworkSnapshot(new NetworkSnapshot(level, name + "-id", name, wlan));
        async Task Wait(Func<bool> done, string what)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!done()) { if (sw.Elapsed.TotalSeconds > 5) throw new Exception("CaptivePortal: timed out waiting for " + what); await Task.Delay(20); }
        }
        PopKind? Up() => module.Current?.Kind;
        void Leave() { now += S(20); module.Tick(); wifi.Evaluate(); }

        module.Start();
        await Wait(() => wifi.CurrentState == PortalState.SignInNeeded, "the sign-in page");
        Check(Up() == PopKind.SignIn && module.Current!.Name == "KIET", "A sign-in shows its pop-up");
        Check(module.Presentation is { Visibility: CardVisibility.Normal } p && p.CardColor == PodVisualSpec.Canary, "It starts short and yellow");
        Leave();
        Check(Up() == null && wifi.IsWaiting, "It leaves, and the sign-in still waits");
        Join(Held); Check(Up() == null, "It shows once per network");

        // The ways back
        IPodModuleAccess access = module;
        var mini = wifi.Mini;
        Check(access.DrawerCard is { Width: 200 }, "The drawer has the sign-in card");
        Check(mini.MiniPresentation is { Visible: true, Text: "Sign in" } m && m.Surface == PodVisualSpec.Canary && m.Icon == MaterialSymbols.CaptivePortal, "The pill says Sign in");
        mini.OnMiniClicked();
        Check(opened.Count == 1 && opened[0] == "http://gateway.kiet.edu/login" && wifi.CurrentState == PortalState.SigningIn, "The pill opens the page");
        Check(access.DrawerCard != null, "The drawer keeps the card while you're signing in");

        // Signing in
        Join(Online);
        Check(Up() == PopKind.Online && access.DrawerCard == null, "Signed in: Connected shows, and the drawer goes back to normal");
        Leave();
        Join(None); Join(Online); Check(Up() == null, "Reconnecting by itself says nothing");
        Check(access.Home is { Title: "KIET", OpenTitle: "KIET" }, "The drawer shows the network");

        // The card's buttons
        async Task Ask() { Join(None); Join(Held); await Wait(() => Up() == PopKind.SignIn, "the pop-up again"); }
        await Ask(); opened.Clear(); module.OnCardClicked();
        Check(opened.Count == 1 && opened[0].Contains("gateway") && Up() == null, "A click opens the page and closes the pop-up");
        await Ask(); disconnects = 0; module.Choose(SignInChoice.NotNow);
        Check(Up() == null && wifi.IsWaiting && disconnects == 0, "Not now only closes the pop-up");
        Join(Online); Check(Up() == PopKind.Online, "and pod still notices that you signed in"); Leave();
        await Ask(); module.Choose(SignInChoice.Disconnect);
        Check(disconnects == 1 && Up() == null && !wifi.IsWaiting && access.DrawerCard == null, "Disconnect leaves the network");
        Join(None); now += S(10); module.Tick(); Check(Up() == null, "which isn't news");
        await Ask(); Join(None); Check(Up() == null, "Leaving the network takes its pop-up along");
        Join(Held, "Cable", wlan: false); await Wait(() => Up() == PopKind.SignIn, "a cable's sign-in"); disconnects = 0; module.Choose(SignInChoice.Disconnect);
        Check(disconnects == 0, "A cable isn't disconnected");

        // Locked
        Join(None); locked = true; Join(Held); await Wait(() => wifi.IsWaiting, "a sign-in while locked");
        Check(Up() == null, "Nothing while locked");
        locked = false; module.OnSessionChanged(); Check(Up() == PopKind.SignIn, "A sign-in found while locked shows after unlocking"); Leave();
        module.OnSessionChanged(); Check(Up() == null, "once");
        module.Watch.OnUpdate(false); Join(None); module.Watch.OnUpdate(true); Join(Held);
        await Wait(() => wifi.IsWaiting, "a sign-in behind another pop-up");
        Check(Up() == PopKind.Update, "It waits its turn");
        locked = true; module.OnSessionChanged(); Check(Up() == null, "Locking clears everything");
        locked = false; module.OnSessionChanged(); Check(Up() == PopKind.SignIn, "but a waiting sign-in comes back"); Leave();

        // By itself
        Join(None); opened.Clear(); settings.UpdateSystemMod(s => s.OpenSignInPage = true);
        Join(Held, "Cafe"); await Wait(() => opened.Count == 1, "the page to open by itself");
        Check(Up() == null, "A page that opened by itself needs no pop-up");
        Join(None); Join(Held, "Cafe"); await Wait(() => Up() == PopKind.SignIn, "the pop-up the second time");
        Check(opened.Count == 1, "It opens by itself once per network"); Leave();
        settings.UpdateSystemMod(s => s.OpenSignInPage = false);

        // Switched off
        Join(Online, "Home"); probes = 0; settings.UpdateSystemMod(s => s.WifiSignIn = false);
        Join(Held, "Hotel"); await Task.Delay(60);
        Check(probes == 0 && !wifi.IsWaiting && Up() == null && !wifi.IsTimerRunning, "With Wi-Fi sign-in off, nothing is looked for");
        now += S(6); module.Tick(); Check(Up() == PopKind.NoInternet && module.Current!.Name == "Home", "it's just no internet"); Leave();
        settings.UpdateSystemMod(s => s.WifiSignIn = true); await Wait(() => Up() == PopKind.SignIn, "the sign-in, once switched on"); Leave();

        // No internet
        Join(Online, "Home"); Join(None); now += S(5); module.Tick();
        Check(Up() == PopKind.NoInternet, "No internet after 5 s"); Join(Online, "Home"); Check(Up() == null, "and it goes as soon as you're back");

        // Pill
        Check(mini.MiniId == "captiveportal.wifi" && mini.MiniName == "Wi-Fi" && !mini.IsExpandable && !mini.DefaultEnabled, "The pill is the one it always was");
        Check(mini.MiniPresentation is { Visible: true, Text: "Home" } on && on.Surface == PodVisualSpec.Malachite && on.Icon == MaterialSymbols.Wifi, "Online, the pill is green with the network's name");
        settings.PrivacyMode = true;
        try { Check(mini.MiniPresentation.Text == "Connected" && access.Home!.Title == "Connected", "Privacy mode hides the network"); } finally { settings.PrivacyMode = false; }
        opened.Clear(); mini.OnMiniClicked(); Join(None);
        Check(mini.MiniPresentation is { Text: "Not connected" } off && off.Icon == MaterialSymbols.WifiOff, "Offline, it says so");
        mini.OnMiniClicked();
        Check(opened.Count == 2 && opened.TrueForAll(o => o == "ms-availablenetworks:"), "Otherwise it opens Windows' network list");

        settings.SystemModEnabled = false;
        Check(!wifi.IsActive && !mini.MiniPresentation.Visible && module.Status == "Off" && module.Presentation.Visibility == CardVisibility.Hidden, "Switched off, all of it stops");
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
