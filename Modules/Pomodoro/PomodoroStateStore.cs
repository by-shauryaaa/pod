using System;
using System.IO;
using System.Text.Json;

namespace AgyPet.Modules.Pomodoro;

// Persists the current session so a restart resumes it on the wall clock. Not secret.
public sealed class PomodoroStateStore
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agPod", "pomodoro.json");

    private readonly string _path;

    public PomodoroStateStore(string path)
    {
        _path = path;
    }

    public PomodoroState Load()
    {
        try
        {
            if (!File.Exists(_path)) return PomodoroState.Idle;
            var state = JsonSerializer.Deserialize<PomodoroState>(File.ReadAllText(_path));
            return state != null && IsValid(state) ? state : PomodoroState.Idle;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return PomodoroState.Idle;
        }
    }

    public void Save(PomodoroState state)
    {
        try
        {
            string dir = Path.GetDirectoryName(_path)!;
            Directory.CreateDirectory(dir);
            string temp = Path.Combine(dir, $"{Guid.NewGuid():N}.tmp");
            File.WriteAllText(temp, JsonSerializer.Serialize(state));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Persistence is best effort; the session continues in memory.
        }
    }

    public void Delete()
    {
        try { if (File.Exists(_path)) File.Delete(_path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static bool IsValid(PomodoroState s) =>
        Enum.IsDefined(s.Phase) && s.Repeat is >= 1 and <= 8 && s.Cycle >= 1 && s.Cycle <= s.Repeat
        && s.FocusMinutes is >= 1 and <= 90 && s.BreakMinutes is >= 1 and <= 30
        && (!s.Running || s.EndsUtc != null) && s.Remaining >= TimeSpan.Zero;
}
