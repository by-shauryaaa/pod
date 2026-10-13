using System;
using System.Collections.Generic;

namespace AgyPet.Modules.Pomodoro;

public enum PomodoroPhase
{
    Idle,
    Focus,
    Break,
    // A break has ended; the next focus waits for Play (unless auto-start is on).
    AwaitingFocus
}

public enum PomodoroTransition
{
    BreakStarted,
    FocusStarted,
    AwaitingFocus,
    SessionComplete
}

// Options read live from settings: they only affect what happens at the next boundary.
public sealed record PomodoroOptions(bool AutoStartFocusAfterBreak, bool BreakAfterLastFocus);

// A session's state. Durations and repeat are a snapshot taken at Play, so editing the
// defaults never changes a session in progress. Times are wall-clock UTC instants.
public sealed record PomodoroState(
    PomodoroPhase Phase,
    int Cycle,
    bool Running,
    DateTimeOffset? EndsUtc,
    TimeSpan Remaining,
    int FocusMinutes,
    int BreakMinutes,
    int Repeat)
{
    public static PomodoroState Idle { get; } = new(PomodoroPhase.Idle, 1, false, null, TimeSpan.Zero, 25, 5, 3);

    public bool IsActive => Phase != PomodoroPhase.Idle;
    public TimeSpan FocusLength => TimeSpan.FromMinutes(FocusMinutes);
    public TimeSpan BreakLength => TimeSpan.FromMinutes(BreakMinutes);
    public TimeSpan PhaseLength => Phase == PomodoroPhase.Break ? BreakLength : FocusLength;
}

public sealed record AdvanceResult(PomodoroState State, IReadOnlyList<PomodoroTransition> Transitions);

public static class PomodoroEngine
{
    public static PomodoroState Start(int focusMinutes, int breakMinutes, int repeat, DateTimeOffset now) =>
        new(PomodoroPhase.Focus, 1, true, now + TimeSpan.FromMinutes(focusMinutes), TimeSpan.FromMinutes(focusMinutes),
            focusMinutes, breakMinutes, Math.Max(1, repeat));

    public static PomodoroState Pause(PomodoroState s, DateTimeOffset now) =>
        !s.Running || s.EndsUtc is not { } ends ? s : s with { Running = false, EndsUtc = null, Remaining = Clamp(ends - now) };

    public static PomodoroState Resume(PomodoroState s, DateTimeOffset now) =>
        s.Running || s.Phase is PomodoroPhase.Idle or PomodoroPhase.AwaitingFocus ? s
            : s with { Running = true, EndsUtc = now + s.Remaining };

    public static PomodoroState StartNextFocus(PomodoroState s, DateTimeOffset now) =>
        s.Phase != PomodoroPhase.AwaitingFocus ? s
            : s with { Phase = PomodoroPhase.Focus, Running = true, EndsUtc = now + s.FocusLength, Remaining = s.FocusLength };

    // The play/pause button: start, pause, resume or begin the waiting focus.
    public static PomodoroState TogglePlay(PomodoroState s, DateTimeOffset now, int focusMinutes, int breakMinutes, int repeat) => s.Phase switch
    {
        PomodoroPhase.Idle => Start(focusMinutes, breakMinutes, repeat, now),
        PomodoroPhase.AwaitingFocus => StartNextFocus(s, now),
        _ => s.Running ? Pause(s, now) : Resume(s, now)
    };

    public static TimeSpan RemainingAt(PomodoroState s, DateTimeOffset now) =>
        s.Running && s.EndsUtc is { } ends ? Clamp(ends - now) : s.Remaining;

    // Remaining share of the current period, for the draining fill (1 = full, 0 = done).
    public static double FractionRemaining(PomodoroState s, DateTimeOffset now)
    {
        if (s.Phase is PomodoroPhase.Idle or PomodoroPhase.AwaitingFocus) return 0;
        double length = s.PhaseLength.TotalSeconds;
        return length <= 0 ? 0 : Math.Clamp(RemainingAt(s, now).TotalSeconds / length, 0, 1);
    }

    // Crosses every boundary that has passed (also after sleep or a restart), stopping where
    // the user must act. Each transition is reported so the caller can notify about the latest.
    public static AdvanceResult Advance(PomodoroState s, DateTimeOffset now, PomodoroOptions options)
    {
        var transitions = new List<PomodoroTransition>();
        while (s.Running && s.EndsUtc is { } boundary && now >= boundary)
        {
            bool lastCycle = s.Cycle >= s.Repeat;
            if (s.Phase == PomodoroPhase.Focus)
            {
                if (!lastCycle || options.BreakAfterLastFocus)
                {
                    s = s with { Phase = PomodoroPhase.Break, EndsUtc = boundary + s.BreakLength, Remaining = s.BreakLength };
                    transitions.Add(PomodoroTransition.BreakStarted);
                }
                else
                {
                    s = Completed(s);
                    transitions.Add(PomodoroTransition.SessionComplete);
                }
            }
            else if (s.Phase == PomodoroPhase.Break)
            {
                if (lastCycle)
                {
                    s = Completed(s);
                    transitions.Add(PomodoroTransition.SessionComplete);
                }
                else if (options.AutoStartFocusAfterBreak)
                {
                    s = s with { Phase = PomodoroPhase.Focus, Cycle = s.Cycle + 1, EndsUtc = boundary + s.FocusLength, Remaining = s.FocusLength };
                    transitions.Add(PomodoroTransition.FocusStarted);
                }
                else
                {
                    s = s with { Phase = PomodoroPhase.AwaitingFocus, Cycle = s.Cycle + 1, Running = false, EndsUtc = null, Remaining = s.FocusLength };
                    transitions.Add(PomodoroTransition.AwaitingFocus);
                }
            }
            else break;
        }
        return new AdvanceResult(s, transitions);
    }

    // Seconds shown round up, so a period shows 25:00 at its start and never 00:00.
    public static int DisplaySeconds(TimeSpan remaining) => (int)Math.Ceiling(Math.Max(0, remaining.TotalSeconds) - 1e-9);

    public static string Format(TimeSpan remaining)
    {
        int total = DisplaySeconds(remaining);
        return $"{total / 60:00}:{total % 60:00}";
    }

    // When the displayed time next changes (or the period ends); null when nothing is running.
    public static DateTimeOffset? NextTick(PomodoroState s, DateTimeOffset now)
    {
        if (!s.Running || s.EndsUtc is not { } ends) return null;
        int shown = DisplaySeconds(ends - now);
        return shown <= 1 ? ends : ends - TimeSpan.FromSeconds(shown - 1);
    }

    private static PomodoroState Completed(PomodoroState s) =>
        s with { Phase = PomodoroPhase.Idle, Cycle = 1, Running = false, EndsUtc = null, Remaining = TimeSpan.Zero };

    private static TimeSpan Clamp(TimeSpan t) => t < TimeSpan.Zero ? TimeSpan.Zero : t;
}
