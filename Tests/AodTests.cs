using System;

using System.Globalization;

using System.IO;

using System.Linq;

using System.Text.Json;

using System.Windows;

using System.Windows.Media;

using AgyPet.Config;

using AgyPet.Controls;

using AgyPet.Modules.Minis;

using AgyPet.Native;

using AgyPet.State;

using AgyPet.Utils;



static class AodTests

{

    private static void Check(bool value, string message)

    {

        if (!value) throw new Exception("AOD: " + message);

    }



    public static void Run()

    {

        Settings();

        OptionsFramework();

        ShowRules();

        Peeks();

        EdgeHits();

        DateTimeMiniFormat();

        BatteryMiniTests();

        Registry();

        Console.WriteLine("AOD: settings (defaults, JSON, legacy config, options framework), show rules, peek timing, top-edge hits, Date & time formatting/scheduling, battery mini and mini registry tests passed.");

    }



    private static void Settings()

    {

        var fresh = new AodSettings();

        Check(!fresh.Enabled && fresh.Trigger == AodTrigger.Always, "off and Always by default");

        Check(fresh.IsMiniEnabled(DateTimeMini.Id, true) && !fresh.IsMiniEnabled("other", false), "unlisted minis use their default");



        var config = new AppConfigData();

        config.Aod.Enabled = true;

        config.Aod.Trigger = AodTrigger.TopCentre;

        config.Aod.Minis[DateTimeMini.Id] = false;

        string json = JsonSerializer.Serialize(config);

        Check(json.Contains("\"TopCentre\""), "trigger saved by name");

        var back = JsonSerializer.Deserialize<AppConfigData>(json)!;

        Check(back.Aod.Enabled && back.Aod.Trigger == AodTrigger.TopCentre && !back.Aod.IsMiniEnabled(DateTimeMini.Id, true), "round trip");



        // A config from before the AOD existed loads with defaults.

        string path = PetConfig.GetConfigPath();

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        File.WriteAllText(path, """{"EnableAntigravity":true,"Aod":null}""");

        var legacy = PetConfig.Load();

        Check(legacy.Aod != null && !legacy.Aod.Enabled && legacy.Aod.Minis != null, "legacy config gets AOD defaults");

        var broken = JsonSerializer.Deserialize<AppConfigData>("""{"Aod":{"Enabled":true,"Trigger":"TopCentre","Minis":null}}""")!;

        broken.Aod.Normalize();

        Check(broken.Aod.Minis != null && broken.Aod.Trigger == AodTrigger.TopCentre, "normalize repairs a null mini map");

    }



    private static void OptionsFramework()

    {

        var dt = MiniRegistry.Get(DateTimeMini.Id)!;

        var s = new AodSettings();



        // Defaults when nothing stored

        Check(s.GetToggle(DateTimeMini.Id, DateTimeMini.ShowDateOption) == true, "toggle default is true");

        Check(s.GetChoice(DateTimeMini.Id, DateTimeMini.DateFormatOption) == "ddd_mmm_d", "choice default is ddd_mmm_d");

        Check(s.GetChoice(DateTimeMini.Id, DateTimeMini.TimeFormatOption) == "system", "choice default is system");



        // Invalid stored choice falls back to default

        s.MiniOptions[DateTimeMini.Id] = new() { ["dateFormat"] = "invalid_format", ["showDate"] = "false" };

        Check(s.GetChoice(DateTimeMini.Id, DateTimeMini.DateFormatOption) == "ddd_mmm_d", "invalid choice falls back to default");

        Check(s.GetToggle(DateTimeMini.Id, DateTimeMini.ShowDateOption) == false, "stored toggle read");



        // Toggle round-trip through JSON

        var config = new AppConfigData();

        config.Aod.MiniOptions[DateTimeMini.Id] = new() { ["showDate"] = "false", ["dateFormat"] = "iso" };

        string json = JsonSerializer.Serialize(config);

        var back = JsonSerializer.Deserialize<AppConfigData>(json)!;

        Check(back.Aod.GetToggle(DateTimeMini.Id, DateTimeMini.ShowDateOption) == false, "JSON round-trip toggle");

        Check(back.Aod.GetChoice(DateTimeMini.Id, DateTimeMini.DateFormatOption) == "iso", "JSON round-trip choice");



        // Normalize repairs null map and drops invalid choices

        var broken = new AodSettings { MiniOptions = null! };

        broken.Normalize();

        Check(broken.MiniOptions != null, "Normalize repairs null MiniOptions");

        broken.MiniOptions![DateTimeMini.Id] = new() { ["dateFormat"] = "bogus", ["validKey"] = "val" };

        broken.Normalize();

        Check(!broken.MiniOptions![DateTimeMini.Id].ContainsKey("dateFormat"), "Normalize pruned invalid choice");



        // ValidateMiniOptions rejection and acceptance

        var invalidOpts = new System.Collections.Generic.Dictionary<string, string> { ["showDate"] = "false", ["showTime"] = "false" };

        var err = dt.ValidateMiniOptions(invalidOpts);

        Check(err == "Show at least the date or the time.", "both off rejected: " + err);

        var validOpts = new System.Collections.Generic.Dictionary<string, string> { ["showDate"] = "true", ["showTime"] = "false" };

        Check(dt.ValidateMiniOptions(validOpts) == null, "valid options accepted");

    }



    private static void ShowRules()

    {

        var always = new AodSettings { Enabled = true, Trigger = AodTrigger.Always };

        var tray = new AodSettings { Enabled = true, Trigger = AodTrigger.TrayIcon };

        bool Show(AodSettings s, bool peeking = false, bool cards = false, bool drawer = false, bool locked = false, bool fullscreen = false, bool minis = true) =>

            AodController.ShouldShow(s, peeking, cards, drawer, locked, fullscreen, minis);



        Check(Show(always), "Always shows when nothing else does");

        Check(!Show(new AodSettings { Trigger = AodTrigger.Always }), "disabled never shows");

        Check(!Show(always, cards: true), "cards take over");

        Check(!Show(always, drawer: true), "drawer takes over");

        Check(!Show(always, locked: true), "hidden while locked");

        Check(!Show(always, fullscreen: true), "hidden over fullscreen apps");

        Check(!Show(always, minis: false), "nothing to show");

        Check(!Show(tray) && Show(tray, peeking: true), "peek triggers show only while peeking");

        Check(!Show(tray, peeking: true, cards: true), "a peek never covers a card");

    }



    private static void Peeks()

    {

        var now = TimeSpan.Zero;

        var aod = new AodController(() => now, useTimer: false);

        int changes = 0;

        aod.Changed += (_, _) => changes++;



        aod.Peek();

        Check(aod.IsPeeking && changes == 1, "peek starts");

        now = TimeSpan.FromSeconds(4.9); aod.Tick();

        Check(aod.IsPeeking, "unvisited peek lasts 5 s");

        now = TimeSpan.FromSeconds(5.1); aod.Tick();

        Check(!aod.IsPeeking && changes == 2, "unvisited peek ends after 5 s");



        aod.Peek();

        aod.SetPointerOver(true);

        now += TimeSpan.FromMinutes(2); aod.Tick();

        Check(aod.IsPeeking, "pointer over holds it");

        aod.SetPointerOver(false);

        now += TimeSpan.FromMilliseconds(AgyPet.Controls.PodVisualSpec.AodPeekAfterLeaveMs - 100); aod.Tick();

        Check(aod.IsPeeking, "grace after the pointer leaves");

        now += TimeSpan.FromMilliseconds(200); aod.Tick();

        Check(!aod.IsPeeking, "ends after the pointer leaves");



        aod.Peek();

        aod.SetMiniExpanded(true);

        now += TimeSpan.FromMinutes(20); aod.Tick();

        Check(aod.IsPeeking, "expanded mini holds peek indefinitely");

        aod.SetMiniExpanded(false); aod.Tick();

        Check(!aod.IsPeeking, "the pointer was away far longer than the leave delay, so collapsing ends the peek at once");



        aod.Peek();

        now += TimeSpan.FromSeconds(4); aod.Peek(); // Cursor still on the edge.

        now += TimeSpan.FromSeconds(4); aod.Tick();

        Check(aod.IsPeeking, "touching the edge again re-arms the peek");



        aod.TogglePeek();

        Check(!aod.IsPeeking, "second tray click hides");

        aod.TogglePeek();

        Check(aod.IsPeeking, "tray click shows");

        aod.EndPeek(); aod.EndPeek();

        Check(!aod.IsPeeking, "EndPeek is idempotent");



        // An expanded mini holds the peek; once it collapses, the AOD goes at the deadline set when the pointer left.

        aod.Peek(); aod.SetPointerOver(true); aod.SetMiniExpanded(true);

        aod.SetPointerOver(false);

        now += TimeSpan.FromSeconds(10); aod.Tick();

        Check(aod.IsPeeking, "an expanded mini holds the peek");

        aod.SetMiniExpanded(false); aod.Tick();

        Check(!aod.IsPeeking, "collapsing doesn't add another leave delay");

        foreach (var provider in AgyPet.Modules.Minis.MiniRegistry.AllProviders)
            Check(provider.DefaultEnabled == (provider.MiniId == AgyPet.Modules.Minis.DateTimeMini.Id), $"only Date & time is on by default ({provider.MiniId})");

        var freshConfig = new AppConfigData();

        Check(freshConfig.PodLeaveDelayMs == 1000, "fresh AppConfigData has PodLeaveDelayMs == 1000");

        Check(AgyPet.Controls.PodVisualSpec.LauncherDismissDelayMs == AgyPet.Controls.PodVisualSpec.PodLeaveDelayMs

            && AgyPet.Controls.PodVisualSpec.AodPeekAfterLeaveMs == AgyPet.Controls.PodVisualSpec.PodLeaveDelayMs, "three leave delay properties are equal");

        string tempJson = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"aod_test_{Guid.NewGuid():N}.json");

        try

        {

            System.IO.File.WriteAllText(tempJson, "{\"PodLeaveDelayMs\": 1234}");

            var oldPath = PetConfig.PathOverride;

            PetConfig.PathOverride = tempJson;

            var loaded = PetConfig.Load();

            PetConfig.PathOverride = oldPath;

            Check(loaded.PodLeaveDelayMs == 1000, "invalid PodLeaveDelayMs 1234 loads as 1000");

        }

        finally

        {

            if (System.IO.File.Exists(tempJson)) System.IO.File.Delete(tempJson);

        }

    }



    private static void EdgeHits()

    {

        var primary = new Rect(0, 0, 2560, 1440);

        Check(TopEdgeWatcher.IsHit(new Point(1280, 0), primary, 1280, 150), "top centre hits");

        Check(TopEdgeWatcher.IsHit(new Point(1400, 2), primary, 1280, 150), "within tolerance and band");

        Check(!TopEdgeWatcher.IsHit(new Point(1280, 3), primary, 1280, 150), "below the edge misses");

        Check(!TopEdgeWatcher.IsHit(new Point(1500, 0), primary, 1280, 150), "outside the band misses");

        var left = new Rect(-1920, -200, 1920, 1080); // Secondary monitor, left and higher.

        Check(TopEdgeWatcher.IsHit(new Point(-960, -200), left, -960, 150), "negative monitor coordinates hit");

        Check(!TopEdgeWatcher.IsHit(new Point(-960, -199 + TopEdgeWatcher.EdgeTolerancePx), left, -960, 150), "relative to that monitor's top");

    }



    private static void DateTimeMiniFormat()

    {

        var noon = new DateTime(2026, 10, 26, 12, 53, 0);

        var evening = new DateTime(2026, 10, 26, 21, 5, 0);

        var testTime = new DateTime(2026, 10, 26, 13, 5, 0);

        var us = CultureInfo.GetCultureInfo("en-US");

        var gb = CultureInfo.GetCultureInfo("en-GB");

        var inCul = CultureInfo.GetCultureInfo("en-IN");

        var de = CultureInfo.GetCultureInfo("de-DE");



        // Default options reproduce today's string exactly (§10.2)

        Check(DateTimeMini.Format(noon, us) == "Mon, Oct 26  12:53pm", "US format: " + DateTimeMini.Format(noon, us));

        Check(DateTimeMini.Format(noon, us, DateTimeMiniOptions.Default) == "Mon, Oct 26  12:53pm", "default options match today's string");

        Check(DateTimeMini.Format(evening, us).EndsWith("9:05pm"), "12-hour evening");

        Check(DateTimeMini.Format(new DateTime(2026, 10, 26, 0, 30, 0), us).EndsWith("12:30am"), "midnight is 12am");

        Check(DateTimeMini.Format(evening, gb).EndsWith("21:05"), "24-hour culture: " + DateTimeMini.Format(evening, gb));

        Check(DateTimeMini.Format(evening, de).EndsWith("21:05"), "German uses 24-hour");

        Check(DateTimeMini.Format(evening, inCul).EndsWith("9:05pm"), "always a colon: " + DateTimeMini.Format(evening, inCul));



        // Every dateFormat choice across en-US, en-GB, en-IN, de-DE

        foreach (var cul in new[] { us, gb, inCul, de })

        {

            var iso = DateTimeMini.Format(testTime, cul, new(true, "iso", false));

            Check(iso == "2026-10-26", "iso is invariant: " + iso);



            var dddd = DateTimeMini.Format(testTime, cul, new(true, "dddd", false));

            Check(dddd == (cul.Name == "de-DE" ? "Montag" : "Monday"), "dddd: " + dddd);



            var num = DateTimeMini.Format(testTime, cul, new(true, "numeric", false));

            Check(num == testTime.ToString(cul.DateTimeFormat.ShortDatePattern, cul), "numeric matches ShortDatePattern: " + num);



            var ddd_mmm_d = DateTimeMini.Format(testTime, cul, new(true, "ddd_mmm_d", false));

            Check(ddd_mmm_d.Contains("26"), "ddd_mmm_d has day: " + ddd_mmm_d);



            var mmm_d = DateTimeMini.Format(testTime, cul, new(true, "mmm_d", false));

            Check(mmm_d.Contains("26"), "mmm_d has day: " + mmm_d);



            var d_mmm = DateTimeMini.Format(testTime, cul, new(true, "d_mmm", false));

            Check(d_mmm.Contains("26"), "d_mmm has day: " + d_mmm);



            var ddd_d = DateTimeMini.Format(testTime, cul, new(true, "ddd_d", false));

            Check(ddd_d.Contains("26"), "ddd_d has day: " + ddd_d);

        }



        // Specific string checks for en-US

        Check(DateTimeMini.Format(testTime, us, new(true, "ddd_mmm_d", false)) == "Mon, Oct 26", "US ddd_mmm_d");

        Check(DateTimeMini.Format(testTime, us, new(true, "mmm_d", false)) == "Oct 26", "US mmm_d");

        Check(DateTimeMini.Format(testTime, us, new(true, "d_mmm", false)) == "26 Oct", "US d_mmm");

        Check(DateTimeMini.Format(testTime, us, new(true, "ddd_d", false)) == "Mon 26", "US ddd_d");



        // 12h, 24h, system

        Check(DateTimeMini.Format(testTime, us, new(false, "iso", true, "12h")) == "1:05pm", "12h format");

        Check(DateTimeMini.Format(testTime, us, new(false, "iso", true, "24h")) == "13:05", "24h format");

        Check(DateTimeMini.Format(testTime, inCul, new(false, "iso", true, "24h")) == "13:05", "literal colon in en-IN 24h");

        Check(DateTimeMini.Format(testTime, us, new(false, "iso", true, "system")) == "1:05pm", "system 12h");

        Check(DateTimeMini.Format(testTime, gb, new(false, "iso", true, "system")) == "13:05", "system 24h");



        // Orders

        Check(DateTimeMini.Format(testTime, us, new(true, "ddd_mmm_d", true, "12h", "date_first")) == "Mon, Oct 26  1:05pm", "order date_first");

        Check(DateTimeMini.Format(testTime, us, new(true, "ddd_mmm_d", true, "12h", "time_first")) == "1:05pm  Mon, Oct 26", "order time_first");



        // Date-only and time-only (no extraneous spaces)

        Check(DateTimeMini.Format(testTime, us, new(true, "ddd_mmm_d", false)) == "Mon, Oct 26", "date only");

        Check(DateTimeMini.Format(testTime, us, new(false, "ddd_mmm_d", true, "12h")) == "1:05pm", "time only");



        var wait = DateTimeMini.UntilNextMinute(new DateTime(2026, 10, 26, 12, 53, 20));

        Check(wait > TimeSpan.FromSeconds(40) && wait < TimeSpan.FromSeconds(40.2), "fires just after the next minute");

        Check(DateTimeMini.UntilNextMinute(new DateTime(2026, 10, 26, 12, 53, 0)) > TimeSpan.FromSeconds(59.9), "on the boundary waits a full minute");



        var fixedMini = new DateTimeMini(() => noon, useTimer: false);

        Check(fixedMini.MiniPresentation.Visible && fixedMini.MiniPresentation.Surface == DateTimeMini.Surface, "always visible, white");

        Check(fixedMini.ValidateMiniOptions(new System.Collections.Generic.Dictionary<string, string> { ["showDate"] = "false", ["showTime"] = "false" }) == "Show at least the date or the time.", "both off rejected");

        fixedMini.SetMiniShowing(true); fixedMini.SetMiniShowing(false);

    }



    private static void BatteryMiniTests()

    {

        var prevReader = BatteryStatus.Reader;

        try

        {

            // Duration formatting boundaries (§11.6)

            Check(BatteryMini.FormatDuration(TimeSpan.FromSeconds(59)) == "<1 min", "under 1 min is <1 min");

            Check(BatteryMini.FormatDuration(TimeSpan.FromMinutes(59)) == "59 min", "59 min");

            Check(BatteryMini.FormatDuration(TimeSpan.FromMinutes(60)) == "1 h", "60 min is 1 h");

            Check(BatteryMini.FormatDuration(TimeSpan.FromMinutes(125)) == "2 h 5 min", "125 min is 2 h 5 min");



            // Icons across levels and states (§11.6)

            Check(BatteryMini.IconFor(new(true, 0, false, false, null, null)) == MaterialSymbols.BatteryAlert, "0% alert");

            Check(BatteryMini.IconFor(new(true, 5, false, false, null, null)) == MaterialSymbols.BatteryAlert, "5% alert");

            Check(BatteryMini.IconFor(new(true, 10, false, false, null, null)) == MaterialSymbols.BatteryAlert, "10% alert");

            Check(BatteryMini.IconFor(new(true, 11, false, false, null, null)) == MaterialSymbols.Battery0Bar, "11% 0 bar");

            Check(BatteryMini.IconFor(new(true, 50, false, false, null, null)) == MaterialSymbols.Battery3Bar, "50% 3 bar");

            Check(BatteryMini.IconFor(new(true, 97, false, false, null, null)) == MaterialSymbols.Battery6Bar, "97% 6 bar");

            Check(BatteryMini.IconFor(new(true, 98, false, false, null, null)) == MaterialSymbols.BatteryFull, "98% full");

            Check(BatteryMini.IconFor(new(true, 100, false, false, null, null)) == MaterialSymbols.BatteryFull, "100% full");

            Check(BatteryMini.IconFor(new(true, 50, true, true, null, null)) == MaterialSymbols.BatteryChargingFull, "charging icon");

            Check(BatteryMini.IconFor(new(true, -1, false, false, null, null)) == MaterialSymbols.BatteryUnknown, "unknown icon");

            Check(BatteryMini.IconFor(new(false, 0, false, false, null, null)) == MaterialSymbols.BatteryUnknown, "no battery icon");



            // §11.3 Table rows

            var s = SettingsService.Instance;

            s.UpdateAod(a =>

            {

                if (!a.MiniOptions.TryGetValue(BatteryMini.Id, out var dict)) a.MiniOptions[BatteryMini.Id] = dict = new();

                dict["showTime"] = "true";

                dict["hideWhenFull"] = "false";

            });



            // 1. On battery, time known: "64%" + "3 h 12 min left", surface white

            var r1 = new BatteryReading(true, 64, false, false, TimeSpan.FromHours(3) + TimeSpan.FromMinutes(12), null);

            var mini = new BatteryMini(() => r1, useTimer: false);

            var p1 = mini.MiniPresentation;

            Check(p1.Visible && p1.Text == "64%" && p1.SecondaryText == "3 h 12 min left" && p1.Surface == Colors.White, "row 1 on battery time known");



            // 2. On battery, time unknown: "64%" + null, surface white

            var r2 = new BatteryReading(true, 64, false, false, null, null);

            mini.UpdateReading(r2);

            var p2 = mini.MiniPresentation;

            Check(p2.Visible && p2.Text == "64%" && string.IsNullOrEmpty(p2.SecondaryText) && p2.Surface == Colors.White, "row 2 on battery time unknown");



            // 3. Charging, time to full known: "64%" + "1 h 20 min to full", surface Malachite

            var r3 = new BatteryReading(true, 64, true, true, null, TimeSpan.FromHours(1) + TimeSpan.FromMinutes(20));

            var miniCharging = new BatteryMini(() => r3, useTimer: false);

            var p3 = miniCharging.UpdateReading(r3);

            Check(p3.Visible && p3.Text == "64%" && p3.SecondaryText == "1 h 20 min to full" && p3.Surface == PodVisualSpec.Malachite, "row 3 charging time known");



            // 4. Charging, unknown: "64%" + "Charging", surface Malachite

            var r4 = new BatteryReading(true, 64, true, true, null, null);

            var p4 = miniCharging.UpdateReading(r4);

            Check(p4.Visible && p4.Text == "64%" && p4.SecondaryText == "Charging" && p4.Surface == PodVisualSpec.Malachite, "row 4 charging unknown");



            // 5. Plugged in, full or not charging: "100%" + "Plugged in", surface white

            var r5 = new BatteryReading(true, 100, false, true, null, null);

            var p5 = mini.UpdateReading(r5);

            Check(p5.Visible && p5.Text == "100%" && p5.SecondaryText == "Plugged in" && p5.Surface == Colors.White, "row 5 plugged in full");



            // Surfaces: Canary at <= 20% on battery, Malachite while charging

            var rLow = new BatteryReading(true, 20, false, false, TimeSpan.FromMinutes(30), null);

            var pLow = mini.UpdateReading(rLow);

            Check(pLow.Surface == PodVisualSpec.Canary, "surface Canary at <= 20% on battery");

            var rLowCharging = new BatteryReading(true, 10, true, true, null, null);

            var pLowCharging = mini.UpdateReading(rLowCharging);

            Check(pLowCharging.Surface == PodVisualSpec.Malachite, "surface Malachite while charging even at <= 20%");

            var rNormal = new BatteryReading(true, 21, false, false, TimeSpan.FromMinutes(60), null);

            var pNormal = mini.UpdateReading(rNormal);

            Check(pNormal.Surface == Colors.White, "surface White above 20%");



            // hideWhenFull option

            s.UpdateAod(a => a.MiniOptions[BatteryMini.Id]["hideWhenFull"] = "true");

            var rFullAc = new BatteryReading(true, 100, false, true, null, null);

            Check(!mini.UpdateReading(rFullAc).Visible, "hideWhenFull hides at 100% on AC");

            var r98Ac = new BatteryReading(true, 98, false, true, null, null);

            Check(!mini.UpdateReading(r98Ac).Visible, "hideWhenFull hides at 98% on AC");

            var r97Ac = new BatteryReading(true, 97, false, true, null, null);

            Check(mini.UpdateReading(r97Ac).Visible, "hideWhenFull shows at 97% on AC");

            var rFullBatt = new BatteryReading(true, 100, false, false, TimeSpan.FromHours(5), null);

            Check(mini.UpdateReading(rFullBatt).Visible, "hideWhenFull does not hide when on battery");

            s.UpdateAod(a => a.MiniOptions[BatteryMini.Id]["hideWhenFull"] = "false");



            // showTime option off removes secondary text

            s.UpdateAod(a => a.MiniOptions[BatteryMini.Id]["showTime"] = "false");

            var pNoTime = mini.UpdateReading(r1);

            Check(string.IsNullOrEmpty(pNoTime.SecondaryText), "showTime off removes secondary text on battery");

            var pNoTimeCharging = mini.UpdateReading(r3);

            Check(string.IsNullOrEmpty(pNoTimeCharging.SecondaryText), "showTime off removes secondary text when charging");

            s.UpdateAod(a => a.MiniOptions[BatteryMini.Id]["showTime"] = "true");



            // HasBattery = false hides from ActiveGroups (§11.1)

            BatteryStatus.Reader = () => new BatteryReading(false, 0, false, false, null, null);

            Check(MiniRegistry.ActiveGroups.All(g => g.Header != "Battery"), "HasBattery = false hides Battery from ActiveGroups");

            BatteryStatus.Reader = () => new BatteryReading(true, 80, false, false, null, null);

            Check(MiniRegistry.ActiveGroups.Any(g => g.Header == "Battery"), "HasBattery = true shows Battery in ActiveGroups");



            // Smoothing: readings of 60, 300 and 62 minutes don't show 300 (§11.6)

            var smoothMini = new BatteryMini(useTimer: false);

            smoothMini.UpdateReading(new BatteryReading(true, 50, true, true, null, TimeSpan.FromMinutes(60)));

            var s1 = smoothMini.MiniPresentation;

            Check(s1.SecondaryText == "1 h to full", "first reading 60 min: " + s1.SecondaryText);

            smoothMini.UpdateReading(new BatteryReading(true, 50, true, true, null, TimeSpan.FromMinutes(300)));

            var s2 = smoothMini.MiniPresentation;

            Check(!s2.SecondaryText!.Contains("5 h") && s2.SecondaryText == "3 h to full", "smoothed 300 min with 60 min: " + s2.SecondaryText);

            smoothMini.UpdateReading(new BatteryReading(true, 50, true, true, null, TimeSpan.FromMinutes(62)));

            var s3 = smoothMini.MiniPresentation;

            Check(!s3.SecondaryText!.Contains("5 h") && s3.SecondaryText == "2 h 20 min to full", "smoothed 62 min with 60 & 300: " + s3.SecondaryText);

        }

        finally

        {

            BatteryStatus.Reader = prevReader;

        }

    }



    private static void Registry()

    {

        Check(MiniRegistry.Providers.FirstOrDefault()?.MiniId == DateTimeMini.Id, "Date & time is the first mini");

        Check(MiniRegistry.Get(DateTimeMini.Id) != null, "lookup by id");

        Check(MiniRegistry.Get(BatteryMini.Id) != null, "lookup battery by id");

        var settings = new AodSettings();

        Check(MiniRegistry.Enabled(settings).Any(p => p.MiniId == DateTimeMini.Id), "on by default");

        settings.Minis[DateTimeMini.Id] = false;

        Check(MiniRegistry.Enabled(settings).All(p => p.MiniId != DateTimeMini.Id), "switch off removes it");



        var appSettings = SettingsService.Instance;

        appSettings.ScreenshotsEnabled = true;

        appSettings.DownloadsEnabled = true;

        var groups = MiniRegistry.ActiveGroups;

        Check(groups.First().Header == "Date & time", "Date & time is first group");

        Check(groups.Any(g => g.Header == "Screenshots" && g.Minis.Count == 2), "Screenshots group has 2 minis");

        Check(groups.Any(g => g.Header == "Downloads" && g.Minis.Count == 1), "Downloads group has 1 mini");



        appSettings.ScreenshotsEnabled = false;

        Check(!MiniRegistry.ActiveGroups.Any(g => g.Header == "Screenshots"), "disabling mod removes its minis");

        appSettings.ScreenshotsEnabled = true;

    }

}

