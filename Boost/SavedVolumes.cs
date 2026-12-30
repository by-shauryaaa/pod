using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace AgyPet.Boost;

// Apps' own volumes, on disk while boost has them turned down. Windows remembers the turned-down level even after the app closes, so
// whatever goes wrong, this file is how it's put back. Entries are added and removed one at a time: an app that's closed, or an output
// that's unplugged, keeps its entry until it's back.
internal sealed class SavedVolumes(string directory)
{
    public const float TurnedDown = 0.01f;
    private const float Tolerance = 1e-5f;

    // Holder is the helper that has the app turned down right now. While it runs, nobody else touches the app.
    internal sealed record Entry(float Level, int Holder, long HolderStarted);

    private readonly string _path = Path.Combine(directory, "volume-boost.json");
    private static readonly (int Id, long Started) Me = Self();

    public bool Any => File.Exists(_path);

    public static float DownLevel(float level) => level * TurnedDown;
    public static bool IsDown(float now, float level) => Math.Abs(now - DownLevel(level)) <= Tolerance;

    // Must succeed before anything is turned down.
    public void Add(IEnumerable<(string Id, float Level)> volumes) => Change(all =>
    {
        foreach (var (id, level) in volumes) all[id] = new(level, Me.Id, Me.Started);
        return 0;
    });

    public void Remove(IEnumerable<string> ids) => Change(all => { foreach (string id in ids) all.Remove(id); return 0; });

    // The app's own level, if it's still turned down from last time.
    public float? LeftOver(string id, float now) => Any && Change(all => all.GetValueOrDefault(id)) is { } entry && IsDown(now, entry.Level) ? entry.Level : null;

    // Returns the entries that are still waiting for their app or output. A volume that someone has changed since is left alone.
    public List<string> PutBack(IReadOnlyCollection<IAppVolume> open) => !Any ? new() : Change(all =>
    {
        var waiting = new List<string>();
        foreach (var (id, entry) in all.ToList())
        {
            if (Alive(entry)) continue;
            var here = open.Where(v => v.Id == id).ToList();
            bool done = here.Count > 0;
            foreach (var volume in here) done &= volume.TryGet(out float now) && (!IsDown(now, entry.Level) || volume.TrySet(entry.Level));
            if (done) all.Remove(id); else waiting.Add(id);
        }
        return waiting;
    });

    public List<string> PutBack()
    {
        if (!Any) return new();
        var open = BoostAudio.AllSessions();
        try { return PutBack(open); }
        finally { foreach (var session in open) session.Release(); }
    }

    public bool AnyHeld => Any && Change(all => all.Values.Any(Alive));

    // Turns every boost off first, for updating, uninstalling and erasing. Returns the names of apps that couldn't be put back.
    public List<string> PutBackEverything()
    {
        if (!Any) return new();
        BoostHelper.StopAll();
        for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 3000 && AnyHeld;) Thread.Sleep(50);
        return PutBack().Select(AppName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // "{output}|\Device\HarddiskVolume3\...\Spotify.exe%b{...}" → "Spotify"
    public static string AppName(string id)
    {
        int bar = id.IndexOf('|'), end = id.LastIndexOf("%b", StringComparison.Ordinal);
        string path = id[(bar + 1)..(end > bar ? end : id.Length)];
        string name = Path.GetFileNameWithoutExtension(path.TrimEnd('\\'));
        return name.Length > 0 ? name : "An app";
    }

    private static (int, long) Self() { using var me = Process.GetCurrentProcess(); return (me.Id, me.StartTime.Ticks); }

    private static bool Alive(Entry entry)
    {
        try { using var process = Process.GetProcessById(entry.Holder); return process.StartTime.Ticks == entry.HolderStarted; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    // pod and its helper both use the file, so only one of them at a time.
    private T Change<T>(Func<Dictionary<string, Entry>, T> change)
    {
        using var turn = new Mutex(false, @"Local\agPod_BoostVolumes");
        try { if (!turn.WaitOne(3000)) throw new IOException("The saved volumes are in use"); }
        catch (AbandonedMutexException) { } // The other one crashed. The file is never half written, so it's fine.
        try
        {
            var all = Read();
            string before = JsonSerializer.Serialize(all);
            T result = change(all);
            if (JsonSerializer.Serialize(all) != before) Write(all);
            return result;
        }
        finally { turn.ReleaseMutex(); }
    }

    private Dictionary<string, Entry> Read()
    {
        if (!Any) return new();
        try { return JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(_path)) ?? new(); }
        catch (JsonException) { File.Move(_path, _path + ".bad", overwrite: true); return new(); }
    }

    private void Write(Dictionary<string, Entry> all)
    {
        if (all.Count == 0) { File.Delete(_path); return; }
        Directory.CreateDirectory(directory);
        string temporary = _path + ".new";
        using (var file = new FileStream(temporary, FileMode.Create)) { JsonSerializer.Serialize(file, all); file.Flush(flushToDisk: true); }
        for (int attempt = 0; ; attempt++)
        {
            try { File.Move(temporary, _path, overwrite: true); return; }
            catch (Exception ex) when (attempt < 5 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(20); } // A virus scanner may be reading it.
        }
    }
}
