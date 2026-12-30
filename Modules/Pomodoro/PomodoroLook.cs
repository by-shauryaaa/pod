using System;
using System.Windows.Media;
using AgyPet.Controls;

namespace AgyPet.Modules.Pomodoro;

// One word that takes the card when a period changes, on MotionElement's clock.
public sealed record PomodoroMoment(string Word, Color Colour, double At)
{
    // The new colour sweeps in, the word arrives and leaves, then the time comes back. In milliseconds.
    public const double SweepMs = 480, WordAt = 140, WordLeaves = 1560, TimeBack = 1700, Length = 1960;
    // The last "done": the card leaves while it's still up.
    public const double DoneShown = 1500;

    public double Age => MotionElement.Time() - At;
}

// The look that carries the time (docs/pomodoro-redesign-plan.md): the digits' weight and how full each round's line is.
public static class PomodoroLook
{
    public const double Heavy = 900, CardLow = 250, ScreenLow = 100;

    // Focus gets heavier, fastest near the end; a break lets it go again, so each period starts as heavy as the last one ended.
    public static double Weight(PomodoroPhase phase, double passed, double low) => phase switch
    {
        PomodoroPhase.Focus => low + (Heavy - low) * Math.Pow(passed, 1.5),
        PomodoroPhase.Break => Heavy - (Heavy - low) * (1 - Math.Pow(1 - passed, 1.5)),
        _ => low
    };

    // How much of the period has gone, from 0 to 1.
    public static double Passed(PomodoroState s, DateTimeOffset now) =>
        s.Phase is PomodoroPhase.Focus or PomodoroPhase.Break ? 1 - PomodoroEngine.FractionRemaining(s, now) : 0;

    // round: from 1. A round is done when its focus is.
    public static double RoundDone(PomodoroPhase phase, int current, int round, double passed) =>
        round < current ? 1 : round > current ? 0 : phase switch { PomodoroPhase.Focus => passed, PomodoroPhase.Break => 1, _ => 0 };
}
