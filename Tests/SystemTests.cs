using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using AgyPet.Config;
using AgyPet.Modules.SystemMod;
using AgyPet.Native;

static partial class SystemTests
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("System: " + message); }
    static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    public static void Run()
    {
        Queue();
        Power();
        Network();
        Devices();
        Registry();
        CarriesOver();
        Module();
        Console.WriteLine("System: queue (replacing, order, keys first, holding, dropping, running out), power, network and device rules, registry watch, carried-over settings and module tests passed.");
    }

    static void Queue()
    {
        static SystemPop Pop(PopKind kind) => new(kind);
        var q = new PopQueue();
        q.Add(Pop(PopKind.CapsOn), S(0));
        q.Add(Pop(PopKind.CapsOff), S(1));
        Check(q.Current?.Kind == PopKind.CapsOff && q.WaitingCount == 0, "Caps Lock again changes the card that's there");
        Check(q.StartedAt == S(1) && q.Next == S(2.4), "and starts its time again");
        q.Tick(S(2.4));
        Check(q.Current == null && q.Next == null, "it leaves by itself, and then nothing is timed");

        q.Add(Pop(PopKind.PluggedIn), S(10));
        q.Add(Pop(PopKind.Update), S(10.1));
        q.Add(Pop(PopKind.Mic), S(10.2));
        q.Add(Pop(PopKind.NoInternet), S(10.3));
        q.Add(Pop(PopKind.Camera), S(10.4));
        Check(q.WaitingCount == 3, "one waits per group");
        q.Tick(S(12.8)); Check(q.Current?.Kind == PopKind.NoInternet, "no internet goes before the camera");
        q.Tick(S(15.6)); Check(q.Current?.Kind == PopKind.Camera, "the newer of two in a group is the one kept");
        q.Tick(S(18.4)); Check(q.Current?.Kind == PopKind.Update, "the update goes last");
        q.Clear();

        q.Add(Pop(PopKind.PluggedIn), S(20));
        q.Add(Pop(PopKind.CapsOn), S(21));
        Check(q.Current?.Kind == PopKind.CapsOn, "keys go first");
        q.Tick(S(22.4));
        Check(q.Current?.Kind == PopKind.PluggedIn && q.Next == S(22.4 + 1.8), "the other comes back for the time it had left");
        Check(q.StartedAt == S(21.4), "without playing its animation again");
        q.Add(Pop(PopKind.CapsOn), S(23.5));
        q.Tick(S(24.9));
        Check(q.Current == null, "with a second or less left it doesn't come back");
        q.Add(Pop(PopKind.CapsOn), S(30)); q.Add(Pop(PopKind.NumOn), S(30.5)); q.Tick(S(31.9));
        Check(q.Current == null, "a key card never comes back");

        q.Add(Pop(PopKind.PluggedIn), S(40)); q.Hold(true, S(41));
        q.Add(Pop(PopKind.CapsOn), S(42));
        Check(q.Current?.Kind == PopKind.PluggedIn && q.WaitingCount == 0, "keys are dropped while you point at another card");
        q.Add(Pop(PopKind.Mic), S(42)); q.Add(Pop(PopKind.Update), S(42));
        q.Tick(S(60)); Check(q.Current?.Kind == PopKind.PluggedIn, "pointing holds it");
        q.Hold(false, S(60));
        Check(q.Current?.Kind == PopKind.Update, "after 10 s of waiting only the ones that last are left");
        q.Close(S(61)); Check(q.Current == null && !q.IsHeld, "a click closes it");

        q.Add(Pop(PopKind.NoInternet), S(70)); q.Add(Pop(PopKind.Mic), S(70));
        q.Remove(p => p.Kind == PopKind.NoInternet, S(71));
        Check(q.Current?.Kind == PopKind.Mic, "one that's no longer true makes room at once");
        q.Update(new SystemPop(PopKind.Mic, "Zoom"));
        Check(q.Current?.Name == "Zoom" && q.StartedAt == S(71), "new details don't start it again");
        q.Clear();
        for (int i = 0; i < 500; i++) q.Add(Pop((PopKind)(i % 20)), S(100));
        Check(q.WaitingCount <= 7, "the waiting line can't grow");
    }

    static void Power()
    {
        static BatteryReading At(int percent, bool ac = false, bool saver = false) => new(true, percent, ac && percent < 100, ac, null, null, saver);
        static bool All(PopKind _) => true;
        PopKind? Read(PowerRules r, BatteryReading b, double at, bool locked = false) => r.Read(b, S(at), All, locked)?.Kind;

        var p = new PowerRules();
        Check(Read(p, At(25), 0) == null, "what's already true at the start isn't news");
        Check(Read(p, At(24), 60) == null, "nor is being low since before");
        Check(Read(p, At(10), 120) == PopKind.LastWarning && Read(p, At(9), 130) == null, "10% is said once");
        Check(Read(p, At(9, ac: true), 200) == PopKind.PluggedIn, "plugged in");
        Check(Read(p, At(100, ac: true), 9000) == PopKind.Full, "fully charged after charging");
        Read(p, At(99, ac: true), 9100);
        Check(Read(p, At(100, ac: true), 9200) == null, "topping up isn't news");
        Check(Read(p, At(100), 9300) == PopKind.Unplugged, "unplugged");
        Check(Read(p, At(31), 9400) == null && Read(p, At(30), 9500) == PopKind.BatteryLow, "low at 30%");
        Check(Read(p, At(30, saver: true), 9501) == PopKind.LowSaver, "Windows turning saver on by itself");
        Check(Read(p, At(33, saver: true), 9600) == null && Read(p, At(30, saver: true), 9700) == null, "not again after a small rise");
        Read(p, At(35, saver: true), 9800);
        Check(Read(p, At(30, saver: true), 9900) == PopKind.LowSaver, "again 5 points up, and it says saver is on");
        Check(Read(p, At(50), 10000) == null && Read(p, At(50, saver: true), 10100) == PopKind.Saver, "saver by hand; turning it off says nothing");

        p = new PowerRules();
        Read(p, At(60), 0);
        Check(Read(p, At(60, ac: true), 1) != null && Read(p, At(60), 5) != null && Read(p, At(60, ac: true), 9) != null, "three plug changes");
        Check(Read(p, At(60), 12) == null && Read(p, At(60, ac: true), 40) == null, "then a loose charger rests");
        Check(Read(p, At(60), 75) == PopKind.Unplugged, "for a minute");

        p = new PowerRules();
        Read(p, At(80, ac: true), 0);
        Check(Read(p, At(80, ac: true), 5000) == null, "stopping at 80% says nothing");
        p = new PowerRules();
        Read(p, At(40), 0);
        Check(Read(p, At(28), 100, locked: true) == null && Read(p, At(28), 200) == PopKind.BatteryLow, "low while locked is said after unlocking");
        p = new PowerRules();
        Read(p, At(28, ac: true), 0);
        Check(p.Read(At(28), S(10), k => k != PopKind.BatteryLow)?.Kind == PopKind.Unplugged, "with battery low off, unplugging at 28% still shows");
        Check(p.Read(new BatteryReading(false, 0, false, false, null, null), S(20), All) == null, "no battery, nothing to say");

        var time = new SystemPop(PopKind.Unplugged, Percent: 72, Time: TimeSpan.FromMinutes(310));
        Check(time.Words(false, false).Detail == "5 h 10 min left" && (time with { Time = null }).Words(false, false).Detail == "72% left", "time left, or the charge until it's known");
        Check(new SystemPop(PopKind.PluggedIn, Percent: 72, Time: TimeSpan.FromMinutes(38)).Words(false, false).Detail == "38 min to full", "time to full");
        Check(new SystemPop(PopKind.Mic, "Zoom").Words(false, true).Title == "An app" && new SystemPop(PopKind.SignIn, "KIET").Words(true, false).Title == "Wi-Fi", "privacy hides names");
    }

    static void Network()
    {
        var n = new NetworkRules();
        n.Network(false, false, "", true, S(0));
        Check(n.Next == null, "offline from the start isn't news");
        n.Network(true, false, "Home", true, S(10)); n.Network(false, false, "", true, S(20));
        Check(n.Tick(S(24.9), () => false) == null && n.Tick(S(25), () => false) is { Kind: PopKind.NoInternet, Name: "Home" }, "no internet after 5 s, with the network it was");
        Check(n.Next == null, "said once");
        n.Network(true, false, "Home", true, S(30)); n.Network(false, false, "", true, S(40)); n.Network(true, false, "Home", true, S(42));
        Check(n.Next == null, "a short drop says nothing");
        n.Network(false, true, "KIET", true, S(50));
        Check(n.Next == null, "a network that wants a sign-in has its own pop-up");
        n.Network(true, false, "Home", true, S(60)); n.Network(false, false, "", true, S(70)); n.Woke(S(71));
        Check(n.Next == S(86) && n.Tick(S(80), () => false) == null, "waking up gets 15 s");
        n.Network(true, false, "Home", true, S(82)); Check(n.Next == null, "and says nothing once it's back");
        n.Network(false, false, "", true, S(90));
        Check(n.Tick(S(4000), () => false) == null && n.Next == S(4015), "a timer that slept through counts as waking up");
        n.Network(true, false, "Home", true, S(4010)); n.Airplane(true, S(4020)); n.Network(false, false, "", true, S(4020));
        Check(n.Tick(S(4025), () => false) == null && n.Next == null, "airplane mode explains it");
        n.Network(true, false, "Home", true, S(4100)); n.Network(false, false, "", true, S(4110));
        n.Airplane(false, S(4105));
        Check(n.Tick(S(4121), () => true) == null, "airplane mode is asked for again at the end");
    }

    static void Devices()
    {
        DeviceUser Mic(string app, long at) => new(false, app, at);
        DeviceUser Cam(string app, long at) => new(true, app, at);
        var d = new DeviceUseRules();
        var stuck = Mic("Crashed", 1);
        d.Read(new[] { stuck }, S(0));
        Check(d.Next == null, "a use from before isn't news");
        d.Read(new[] { stuck, Mic("Zoom", 5) }, S(10)); d.Read(new[] { stuck, Mic("Zoom", 5), Cam("Zoom", 6) }, S(10.3));
        Check(d.Tick(S(10.5)) == null && d.Tick(S(10.6)) == (PopKind.MicAndCamera, "Zoom") && d.Next == null, "both together");
        d.Read(new[] { stuck }, S(100));
        d.Read(new[] { stuck, Mic("Zoom", 7) }, S(130));
        Check(d.Tick(S(131)) == null, "quiet for 60 s after stopping");
        d.Read(new[] { stuck }, S(140)); d.Read(new[] { stuck, Mic("Zoom", 8) }, S(201));
        Check(d.Tick(S(202)) == (PopKind.Mic, "Zoom"), "then news again");
        d.Read(new[] { stuck, Mic("Zoom", 8), Cam("Zoom", 9) }, S(210));
        Check(d.Tick(S(211)) == (PopKind.Camera, "Zoom"), "a camera added later is just the camera");
        d.Read(new[] { stuck, Cam("Crashed", 10) }, S(300));
        Check(d.Tick(S(301)) == (PopKind.Camera, "Crashed"), "a crashed app's old mic doesn't make it both");
        d.Read(new[] { stuck, Mic("Blip", 11) }, S(400)); d.Read(new[] { stuck }, S(400.3));
        Check(d.Next == null && d.Tick(S(401)) == null, "a use shorter than 0.6 s says nothing");
        d.Read(new[] { stuck, Mic("Restarts", 20) }, S(500)); d.Tick(S(501));
        d.Read(new[] { stuck, Mic("Restarts", 21) }, S(530));
        Check(d.Tick(S(531)) == null, "starting again straight away is quiet too");
        d.Read(new[] { Mic(@"C:\Windows\System32\svchost.exe", 30), Mic(DeviceUse.AppOf((uint)Environment.ProcessId), 31) }, S(600));
        Check(d.Next == null, "Windows' services and pod itself don't count");
        Check(DeviceUse.NameOf(@"C:\No\Such App.exe") == "Such App", "a missing exe still has a name");
        Check(DeviceUse.NameOf("Contoso.VideoCalls_123") == "Video Calls", "so does an unknown Store app");
        Check(DeviceUse.AppOf(0) == "" && DeviceUse.AppOf(uint.MaxValue - 3) == "", "a process that's gone has no app");
        // The real listener, twice: it says how things are once it has settled in, and lets go when it's told to.
        for (int i = 0; i < 2; i++)
        {
            using var told = new System.Threading.ManualResetEventSlim();
            using (new DeviceWatch(mic: true, camera: true, _ => told.Set())) Check(told.Wait(5000), "the live listener reports");
        }
    }

    static void Registry()
    {
        string path = @"Software\pod-test-" + Guid.NewGuid().ToString("N");
        using (Microsoft.Win32.Registry.CurrentUser.CreateSubKey(path + @"\Deep")) { }
        try
        {
            int told = 0;
            using var news = new AutoResetEvent(false);
            var watch = RegistryWatch.Start(Microsoft.Win32.Registry.CurrentUser, path, () => { told++; news.Set(); })!;
            Check(news.WaitOne(3000), "it reads once to begin with");
            for (int i = 1; i <= 3; i++)
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path + @"\Deep", true)!) key.SetValue("n", i);
                Check(news.WaitOne(3000), $"change {i} is noticed");
            }
            watch.Dispose();
            int before = told;
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path + @"\Deep", true)!) key.SetValue("n", 9);
            Check(!news.WaitOne(300) && told == before, "nothing after it's over");
            Check(RegistryWatch.Start(Microsoft.Win32.Registry.CurrentUser, path + @"\Missing", () => { }) == null, "a missing key isn't watched");
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(path); }
    }

    static void CarriesOver()
    {
        string? before = PetConfig.PathOverride;
        string file = Path.Combine(Path.GetTempPath(), $"agpod-system-{Guid.NewGuid():N}.json");
        PetConfig.PathOverride = file;
        try
        {
            File.WriteAllText(file, """{"CaptivePortal":{"Enabled":true,"AutoOpen":true}}""");
            var c = PetConfig.Load();
            Check(c.SystemMod is { Enabled: true, OpenSignInPage: true, CapsLock: true, UpdateRestart: true }, "Wi-Fi sign-in on becomes System on, with every pop-up");
            Check(File.ReadAllText(file).Contains("\"AutoOpen\": true"), "the old settings stay for an older pod");
            // Held for a moment by another program, like a virus scan: the save still gets there.
            var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            var letGo = System.Threading.Tasks.Task.Run(() => { System.Threading.Thread.Sleep(40); held.Dispose(); });
            c.SystemMod.Enabled = false; PetConfig.Save(c); letGo.Wait();
            Check(!PetConfig.Load().SystemMod.Enabled, "A save waits for a locked file");
            c.SystemMod.Enabled = true; PetConfig.Save(c);
            c.SystemMod.Enabled = false; PetConfig.Save(c);
            Check(!PetConfig.Load().SystemMod.Enabled, "it's carried over only once");
            File.WriteAllText(file, """{"CaptivePortal":{"Enabled":false}}""");
            Check(!PetConfig.Load().SystemMod.Enabled, "Wi-Fi sign-in off stays off");
        }
        finally { PetConfig.PathOverride = before; File.Delete(file); }
    }

    // Prints what's noticed on this PC, for trying things by hand: --system-listen [seconds]
    public static void Listen(int seconds)
    {
        var window = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("pod system test") { WindowStyle = 0 });
        var watch = new SystemWatch(new SystemServices());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        watch.Noticed += pop => Console.WriteLine($"{clock.Elapsed.TotalSeconds,6:0.00} {pop.Kind}: {pop.Words(false, false)}");
        watch.Apply(new SystemModSettings { Enabled = true }, window);
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => { watch.Tick(); if (clock.Elapsed.TotalSeconds > seconds) frame.Continue = false; };
        timer.Start();
        Console.WriteLine($"Listening to {watch.WatchCount} watches, keys and power for {seconds} s");
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        watch.Apply(null, window);
        Check(watch.WatchCount == 0, "everything is let go");
    }
}
