using System;

namespace AgyPet.Config;

// Pomodoro module settings stored in config.json. The running session lives separately
// (see Modules/Pomodoro/PomodoroStateStore) so ticking never rewrites the config.
public class PomodoroSettings
{
    public bool Enabled { get; set; } = false;
    public int FocusMinutes { get; set; } = 25;
    public int BreakMinutes { get; set; } = 5;
    public int Repeat { get; set; } = 3;
    // Off: after a break the next focus waits for Play.
    public bool AutoStartFocusAfterBreak { get; set; } = false;
    // Off: the session ends right after the last focus.
    public bool BreakAfterLastFocus { get; set; } = false;
    public bool NotificationsEnabled { get; set; } = false;

    public const int MinFocus = 5, MaxFocus = 90;
    public const int MinBreak = 1, MaxBreak = 30;
    public const int MinRepeat = 1, MaxRepeat = 8;

    // Focus moves in 5-minute steps, or 1-minute steps below 10 minutes.
    public static int StepFocus(int minutes, int direction)
    {
        int step = direction > 0 ? (minutes < 10 ? 1 : 5) : (minutes <= 10 ? 1 : 5);
        int next = minutes + Math.Sign(direction) * step;
        // Snap back onto the 5-minute grid above 10 after manual edits.
        if (next > 10 && next % 5 != 0) next = direction > 0 ? (next / 5 + 1) * 5 : next / 5 * 5;
        return Math.Clamp(next, MinFocus, MaxFocus);
    }

    // Where a drag may land: on the same steps.
    public static int SnapFocus(int minutes) => Math.Clamp(minutes > 10 ? (int)Math.Round(minutes / 5.0) * 5 : minutes, MinFocus, MaxFocus);

    public static int StepBreak(int minutes, int direction) => Math.Clamp(minutes + Math.Sign(direction), MinBreak, MaxBreak);

    public static int StepRepeat(int count, int direction) => Math.Clamp(count + Math.Sign(direction), MinRepeat, MaxRepeat);

    public void Normalize()
    {
        FocusMinutes = Math.Clamp(FocusMinutes, MinFocus, MaxFocus);
        BreakMinutes = Math.Clamp(BreakMinutes, MinBreak, MaxBreak);
        Repeat = Math.Clamp(Repeat, MinRepeat, MaxRepeat);
    }
}
