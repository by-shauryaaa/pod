using System;

namespace AgyPet.State;

public static class PodPause
{
    public static DateTime? Until { get; private set; } // local time; DateTime.MaxValue = until resumed
    public static bool IsPaused => Until is { } u && (u == DateTime.MaxValue || u > Clock());
    public static Func<DateTime> Clock { get; set; } = () => DateTime.Now; // tests replace it
    public static event EventHandler? Changed;

    public static void PauseFor(TimeSpan span)
    {
        Until = Clock() + span;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static void PauseUntilTomorrow()
    {
        Until = Clock().Date.AddDays(1); // (00:00)
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static void PauseIndefinitely()
    {
        Until = DateTime.MaxValue;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static void Resume()
    {
        Until = null;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    public static string Describe()
    {
        if (Until == null) return "";
        if (Until == DateTime.MaxValue) return "Paused";
        var now = Clock();
        var u = Until.Value;
        if (u <= now) return "";
        if (u == now.Date.AddDays(1)) return "Paused until tomorrow";
        if (u.Date == now.Date && u - now < TimeSpan.FromHours(24))
            return $"Paused until {u:t}";
        return "Paused";
    }
}
