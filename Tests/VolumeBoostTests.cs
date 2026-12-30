using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AgyPet.Boost;
using AgyPet.Config;
using AgyPet.Controls;

// Volume boost without real sound: the limiter, the speed correction, the saved volumes and the rules for when it runs.
// VolumeBoostTest measures the rest on a real output.
static class VolumeBoostTests
{
    private static void Check(bool value, string message) { if (!value) throw new Exception("Volume boost: " + message); }

    public static void Run()
    {
        Limits(); Speed(); Saved(); Rules(); Failures(); Settings(); Button();
        Console.WriteLine("Volume boost: limiter, delay correction, saved volumes, when it runs, failures, settings and button tests passed.");
    }

    private static void Limits()
    {
        const uint rate = 48000;
        var quiet = new Limiter(rate, 0.89f);
        for (int i = 0; i < 4800; i++)
        {
            float s = 0.5f * MathF.Sin(i * 0.1f);
            quiet.Next(s, -s, out float left, out float right);
            if (i >= 96) Check(Math.Abs(left - 0.5f * MathF.Sin((i - 96) * 0.1f)) < 1e-6 && left == -right, "sound under the ceiling only comes 2 ms later");
        }
        Check(quiet.LimitedShare == 0, "quiet sound isn't limited");

        var loud = new Limiter(rate, 0.89f); var random = new Random(7); float most = 0, step = 0, before = 0;
        for (int i = 0; i < rate; i++)
        {
            float s = (i / 4864 % 2 == 0 ? 3f : 0.1f) * MathF.Sin(i % 128 * MathF.Tau / 128);
            loud.Next(s, s, out float left, out _);
            most = Math.Max(most, Math.Abs(left)); step = Math.Max(step, Math.Abs(left - before)); before = left;
        }
        Check(most <= 0.89f && loud.LimitedShare > 0.3, $"peaks stay under the ceiling ({most})");
        Check(step < 0.2f, $"and are turned down, not cut off ({step})");
        for (int i = 0; i < 1000; i++) { loud.Next((float)random.NextDouble() * 200, -200, out float left, out float right); Check(Math.Abs(left) <= 0.89f && Math.Abs(right) <= 0.89f, "even far too loud sound stays under it"); }
    }

    private static void Speed()
    {
        Check(BoostEngine.CorrectionFor(20) == 0 && Math.Abs(BoostEngine.CorrectionFor(25) - 0.0005) < 1e-9, "5 ms too late: 0.05 % faster");
        Check(BoostEngine.CorrectionFor(90) == 0.001 && BoostEngine.CorrectionFor(0) == -0.001, "never more than 0.1 %");
        foreach (double speed in new[] { 1.001, 0.999 })
        {
            var stretcher = new Stretcher { Speed = speed }; var made = new float[8]; int count = 0;
            for (int i = 0; i < 480000; i++) count += stretcher.Next(0.25f, 0.25f, made);
            Check(Math.Abs(count - 480000 / speed) < 2 && Math.Abs(made[0] - 0.25f) < 1e-4, $"speed {speed} gives the right length ({count}) at the same level");
        }
    }

    private sealed class FakeVolume(string id, float level) : IAppVolume
    {
        public string Id => id; public float Level = level; public bool Broken;
        public bool TryGet(out float level) { level = Level; return !Broken; }
        public bool TrySet(float level) { if (!Broken) Level = level; return !Broken; }
    }

    private static void Saved()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"agpod-boost-{Guid.NewGuid():N}"), file = Path.Combine(folder, "volume-boost.json");
        // While its helper runs, an app is left alone; so pretend the helper has exited.
        void Exit() { string text = File.ReadAllText(file); File.WriteAllText(file, System.Text.RegularExpressions.Regex.Replace(text, "\"HolderStarted\":\\d+", "\"HolderStarted\":1")); }
        try
        {
            var saved = new SavedVolumes(folder);
            Check(!saved.Any && saved.PutBack(Array.Empty<IAppVolume>()).Count == 0, "nothing saved, nothing to do");
            saved.Add(new[] { ("a", 0.6f), ("b", 1f), ("c", 0.5f) });
            var a = new FakeVolume("a", 0.006f); var b = new FakeVolume("b", 0.01f); var c = new FakeVolume("c", 0.8f);
            Check(saved.AnyHeld && saved.PutBack(new[] { a, b, c }).Count == 0 && a.Level == 0.006f, "a running helper's apps are left alone");
            Exit();
            Check(!saved.AnyHeld && saved.PutBack(new[] { a, c }) is ["b"], "a closed app keeps waiting");
            Check(a.Level == 0.6f && c.Level == 0.8f, "put back, except where the user picked something else");
            Check(new SavedVolumes(folder).LeftOver("b", 0.01f) == 1f && saved.LeftOver("b", 0.3f) == null && saved.LeftOver("a", 0.006f) == null, "only what's still turned down is left over");
            b.Broken = true; Check(saved.PutBack(new[] { b }).Count == 1 && saved.Any, "an app that can't be changed keeps waiting");
            b.Broken = false; var second = new FakeVolume("b", 0.01f);
            Check(saved.PutBack(new[] { b, second }).Count == 0 && b.Level == 1 && second.Level == 1 && !File.Exists(file), "both of its sounds, and then the file goes");
            File.WriteAllText(file, "{ half"); Check(saved.PutBack(Array.Empty<IAppVolume>()).Count == 0 && !saved.Any && File.Exists(file + ".bad"), "a damaged file doesn't stop anything");
            Check(SavedVolumes.AppName(@"{0.0.0.00000000}.{16b5}|\Device\HarddiskVolume3\Apps\Spotify.exe%b{0000}") == "Spotify" && SavedVolumes.AppName("") == "An app", "app names");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private sealed class FakeRun(BoostTarget target, float gain) : IBoostRun
    {
        public BoostTarget Target => target; public float Level = gain; public bool Stopped, Over; public BoostEnd? Why;
        public float Gain { set => Level = value; }
        public bool Ended => Over; public BoostEnd? End => Why;
        public void Stop() { Stopped = Over = true; Why = BoostEnd.Asked; }
        public void Finish(BoostEnd? why) { Over = true; Why = why; }
    }

    private sealed class Rig
    {
        public double Now; public List<BoostTarget> Playing = new() { new(7, "speakers") }; public bool Mic, Left; public int PutBacks; public int? Percent = 100;
        public List<FakeRun> Runs = new(); public VolumeBoost Boost; public FakeRun Last => Runs[^1];
        public static readonly Func<string, string?, bool> App = (_, _) => true;
        public Rig()
        {
            Boost = new(new BoostServices { UseTimer = false, Clock = () => TimeSpan.FromSeconds(Now), Playing = _ => Playing, UsesMicrophone = _ => Mic,
                Start = (target, gain) => { Runs.Add(new(target, gain)); return Last; }, PutBack = () => { PutBacks++; return Left; }, AnySaved = () => Left, Volume = _ => Percent });
        }
        public BoostStatus At(double seconds) { Now = seconds; Boost.Tick(); return Boost.Status; }
        public void Want(bool playing = true, string app = "Spotify", float gain = 2, params string[] outputs) => Boost.Want(new(app, App, playing, outputs.ToDictionary(o => o, _ => gain)));
    }

    private static void Rules()
    {
        var rig = new Rig();
        Check(rig.At(0) == BoostStatus.Off && rig.Runs.Count == 0, "off by default");
        rig.Want(outputs: "speakers");
        Check(rig.At(1).State == BoostState.On && rig.Last.Target == new BoostTarget(7, "speakers") && rig.Last.Level == 2, "on: starts for the playing app, on its output");
        rig.Want(gain: 2.8f, outputs: "speakers"); rig.At(2);
        Check(rig.Runs.Count == 1 && rig.Last.Level == 2.8f, "another level: the same helper");
        rig.Playing.Insert(0, new(8, "speakers")); rig.At(3);
        Check(rig.Runs.Count == 1, "a second process of the app doesn't restart it");

        rig.Want(playing: false, gain: 2.8f, outputs: "speakers");
        Check(rig.At(4).State == BoostState.On && rig.At(13).State == BoostState.On && !rig.Last.Stopped, "paused: waits 10 seconds");
        Check(rig.At(14.1).State == BoostState.Off && rig.Last.Stopped && rig.PutBacks == 1, "then stops");
        rig.Want(gain: 2.8f, outputs: "speakers"); rig.At(20);
        Check(rig.Runs.Count == 2, "and starts again with the music");

        rig.Playing = new() { new(7, "headphones") };
        Check(rig.At(21).State == BoostState.Off && rig.Last.Stopped && rig.Runs.Count == 2, "headphones plugged in: not boosted");
        rig.Want(outputs: new[] { "speakers", "headphones" }); rig.At(22);
        Check(rig.Runs.Count == 3 && rig.Last.Target.DeviceId == "headphones", "unless boost is on for them too");
        rig.Mic = true;
        Check(rig.At(23) is { State: BoostState.Unavailable, Reason: not null } && rig.Last.Stopped, "a call: stops and says why");
        rig.Mic = false; Check(rig.At(24).State == BoostState.On && rig.Runs.Count == 4, "after the call: on again");
        rig.Want(); Check(rig.At(25).State == BoostState.Off && rig.Last.Stopped, "turned off");

        rig = new Rig(); var down = new List<string>(); rig.Boost.TurnedDown += down.Add;
        rig.Boost.Want(new("Spotify", Rig.App, true, new Dictionary<string, float> { ["speakers"] = 1.4f, ["headphones"] = 2.8f })); rig.At(0);
        Check(rig.Last.Level == 1.4f && rig.Boost.Running, "every output has its own level");
        rig.Playing = new() { new(7, "headphones") }; rig.At(1);
        Check(rig.Last.Level == 2.8f && down.Count == 0, "also when the sound moves");
        rig.Percent = null; rig.At(2); Check(rig.Boost.Running, "a volume that can't be read changes nothing");
        rig.Percent = 98; Check(rig.At(3).State == BoostState.Off && !rig.Boost.Running && down is ["headphones"], "the volume keys took it below 100 %: off, and says so");

        rig = new Rig { Left = true }; rig.Boost.Start(); rig.At(0);
        Check(rig.PutBacks == 1 && rig.Runs.Count == 0, "volumes left from last time are put back without boosting");
        rig.At(5); rig.Left = false; rig.At(10); rig.At(15);
        Check(rig.PutBacks == 3, "tried until nothing is left");
        rig.Want(outputs: "speakers"); rig.At(16); rig.Boost.Dispose();
        Check(rig.Last.Stopped, "closing pod stops it");
    }

    private static void Failures()
    {
        var rig = new Rig(); rig.Want(outputs: "speakers"); rig.At(0);
        rig.Last.Finish(null); rig.At(1);
        Check(rig.PutBacks == 1 && rig.Runs.Count == 1, "a crashed helper: volumes first");
        rig.At(3); Check(rig.Runs.Count == 2, "then another try");
        for (int i = 0; i < 10; i++) { rig.Last.Finish(BoostEnd.Failed); rig.At(4 + i * 2); rig.At(5.6 + i * 2); }
        Check(rig.Runs.Count == VolumeBoost.MostFailures && rig.Boost.Status is { State: BoostState.Unavailable, Reason: "Boost stopped" }, $"gives up after five ({rig.Runs.Count})");
        rig.Want(); rig.At(30); rig.Want(outputs: "speakers"); rig.At(31);
        Check(rig.Runs.Count == 6 && rig.Boost.Status.State == BoostState.On, "off and on again: a fresh start");
        rig.At(200); rig.Last.Finish(BoostEnd.OutputLost); rig.At(201); rig.At(203);
        Check(rig.Runs.Count == 7, "Windows audio restarted: reconnects");
        rig.Last.Finish(BoostEnd.Silent); rig.At(204); rig.At(210);
        Check(rig.Runs.Count == 7 && rig.Boost.Status.Reason == "Can't boost this", "protected sound: says so and leaves it");
        rig.Want(app: "Zen", outputs: "speakers"); rig.At(211); Check(rig.Runs.Count == 8, "another app may still work");
        rig.Last.Finish(BoostEnd.Asked); rig.At(212); rig.At(250);
        Check(rig.Runs.Count == 8, "stopped by the installer: stays off for a minute");
        rig.At(273); Check(rig.Runs.Count == 9, "then carries on");
        rig.Last.Finish(BoostEnd.AppClosed); rig.Playing.Clear();
        Check(rig.At(274).State == BoostState.Off && rig.Runs.Count == 9, "the app closed");
    }

    private static void Settings()
    {
        var m = new MusicSettings { Boost = new() { ["a"] = new() { On = true, Level = (BoostLevel)9 }, [" "] = new(), ["b"] = null! } }; m.Normalize();
        Check(m.Boost.Count == 1 && m.Boost["a"] is { On: true, Level: BoostLevel.Medium }, "bad settings are repaired");
        Check(Math.Abs(20 * Math.Log10(MusicSettings.BoostGain(BoostLevel.Low)) - 3) < 0.01 && Math.Abs(20 * Math.Log10(MusicSettings.BoostGain(BoostLevel.Medium)) - 6) < 0.01
            && Math.Abs(20 * Math.Log10(MusicSettings.BoostGain(BoostLevel.High)) - 9) < 0.01, "+3, +6 and +9 dB");
        var read = System.Text.Json.JsonSerializer.Deserialize<MusicSettings>("{\"Enabled\":true}")!; read.Normalize();
        Check(read.AllowBoost && read.Boost.Count == 0, "older settings: allowed, off everywhere");
        m.Boost["a"].Level = BoostLevel.High;
        read = System.Text.Json.JsonSerializer.Deserialize<MusicSettings>(System.Text.Json.JsonSerializer.Serialize(m))!; read.Normalize();
        Check(read.Boost["a"] is { On: true, Level: BoostLevel.High }, "the level is remembered");
    }

    private static void Button()
    {
        double now = 1000; var time = MotionElement.Time; MotionElement.Time = () => now;
        try
        {
            var pill = new MusicVolumePill(); var levels = new List<int>(); var steps = new List<int>(); int bolt = 0;
            pill.BoostLevelRequested += levels.Add; pill.VolumeChangeRequested += steps.Add; pill.BoostPressed += () => bolt++;
            var surface = System.Windows.Media.Colors.Pink; int volume = 96, level = 0;
            void Show(string? problem = null, bool muted = false, bool boosts = true) => pill.Apply(new(volume, muted), OutputKind.Speaker, boosts ? new(level, problem) : null, null, surface, false);
            void Up(int notches = 1) { for (int i = 0; i < notches; i++) { int l = levels.Count, s = steps.Count; pill.Scroll(120); if (levels.Count > l) level = levels[^1]; if (steps.Count > s) volume = Math.Clamp(volume + steps[^1], 0, 100); Show(); now += 30; } }
            void Down(int notches = 1) { for (int i = 0; i < notches; i++) { int l = levels.Count, s = steps.Count; pill.Scroll(-120); if (levels.Count > l) level = levels[^1]; if (steps.Count > s) volume = Math.Clamp(volume + steps[^1], 0, 100); Show(); now += 30; } }

            Show(); Check(!pill.ShowsBolt, "below 100 % there's no bolt");
            Up(20); Check(volume == 100 && level == 0 && pill.ShowsBolt, $"one long scroll stops at 100 % ({volume}, {level})");
            now += 200; Up(3); Check(level == 0, "a short pause isn't a new push");
            now += 300; Up(6); Check(level == 1 && pill.Words == "Low boost" && Math.Abs(pill.BlackShare - 1 / 3.0) < .001, $"a new push goes one level up, however long it is ({level})");
            now += 300; Up(6); now += 300; Up(6); Check(level == 3 && pill.Words == "High boost" && pill.BlackShare == 1 && pill.NumberWeight == 900, "then medium and high");
            now += 300; Up(6); Check(level == 3, "and no further");
            Down(20); Check(level == 0 && volume == 66 && !pill.ShowsBolt && pill.Words == "", $"down has no stops: all the levels, then the volume ({level}, {volume})");

            volume = 100; Show(boosts: false); now += 1000; Up(); Check(level == 0 && !new MusicVolumePill().ShowsBolt, "no boost where it can't work");
            level = 2; Show("Can't boost this"); Check(pill.Words == "Can't boost this" && pill.BlackShare == 0 && pill.ShowsBolt, "a problem is spelled out, without the black fill");
            Show(muted: true); Check(pill.IsMuted && pill.FillShare == 0 && pill.BlackShare == 0 && pill.Words == "" && !pill.ShowsBolt, "a muted pill is an empty pill");

            level = 1; Show(); pill.Press(168); pill.Release(); Check(bolt == 0, "letting go elsewhere isn't a press");
            var dragged = new List<int>(); pill.VolumeDragged += dragged.Add;
            volume = 50; level = 0; Show(); pill.Press(170); pill.DragTo(172); Check(dragged.Count == 0 && !pill.IsDragging, "a click doesn't change the volume, wherever it lands");
            pill.DragTo(170 - 18.4); Check(dragged is [40] && pill.IsDragging, $"a drag starts from the volume it was ({string.Join(",", dragged)})");
            pill.DragTo(400); Check(dragged[^1] == 100, "and ends at 100 %"); volume = 100; Show(); pill.Release();
            Up(2); Check(level == 0, "dragging to the end and scrolling on isn't a push either");
        }
        finally { MotionElement.Time = time; }
    }
}
