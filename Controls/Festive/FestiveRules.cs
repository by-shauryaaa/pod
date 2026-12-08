using System;
using AgyPet.Models;

namespace AgyPet.Controls.Festive;

// The dates and triggers for Ultra Festive (docs/ultra-festive-plan.md). All times are local.
public static class FestiveRules
{
    public const double CountdownSeconds = 60;

    // 22 to 31 December, and a few minutes of the new year so the fireworks get their audience.
    public static bool IsSeason(DateTime t) =>
        (t.Month == 12 && t.Day >= 22) || (t.Month == 1 && t.Day == 1 && t.TimeOfDay < TimeSpan.FromMinutes(10));

    // The share of the lights still on in the year's last minute; null the rest of the time.
    public static double? Countdown(DateTime t)
    {
        if (t.Month != 12 || t.Day != 31) return null;
        double left = (new DateTime(t.Year + 1, 1, 1) - t).TotalSeconds;
        return left <= CountdownSeconds ? left / CountdownSeconds : null;
    }

    // Midnight came between two looks at the clock. A computer that slept through it gets no fireworks at breakfast.
    public static bool NewYearBetween(DateTime before, DateTime now) =>
        now.Month == 1 && now.Day == 1 && now.TimeOfDay < TimeSpan.FromSeconds(30) && before.Year == now.Year - 1;

    // On the hour on Christmas Eve.
    public static bool SantaHourBetween(DateTime before, DateTime now) =>
        now.Month == 12 && now.Day == 24 && now.Minute == 0 && now.Hour != before.Hour;
}

// Notices Antigravity finishing a long task. Waiting for an approval is part of the task.
public sealed class LongTaskWatch
{
    public static readonly TimeSpan Long = TimeSpan.FromMinutes(3);
    private DateTime? _since;

    public bool Update(PetState state, DateTime now)
    {
        if (state is PetState.Working or PetState.NeedsApproval)
        {
            _since ??= now;
            return false;
        }
        bool done = state == PetState.Done && _since is DateTime s && now - s >= Long;
        _since = null;
        return done;
    }
}
