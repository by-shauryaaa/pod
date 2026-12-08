using System;
using AgyPet.Modules.Pomodoro;

namespace AgyPet.Controls.Snow;

// How frosty the pod is, 0 to 1 (docs/snow-plan.md): freezes while the pod is up, thaws while it's idle, follows a
// running Pomodoro, and melts at once for an approval.
public sealed class FrostModel
{
    public const double FreezeSeconds = 25 * 60, ThawSeconds = 5 * 60, MeltSeconds = .6, TimerCatchUpSeconds = 20;
    private const double PreviewFreezeSeconds = 35, PreviewThawSeconds = 6;

    private double _level, _preview;

    public double Level => Math.Max(_level, _preview);

    // Icicles come once the pod is half frosted.
    public double Ice => Math.Clamp((Level - .5) / .5, 0, 1);

    public void Reset() { _level = _preview = 0; }

    // active: the pod is up. melt: something must be readable right now. timer: the level a Pomodoro asks for, if one is on.
    public void Step(double dt, bool active, bool melt, double? timer, bool previewing)
    {
        if (dt <= 0) return;
        if (melt)
        {
            _level -= dt / MeltSeconds;
            _preview -= dt / MeltSeconds;
        }
        else
        {
            if (timer is double t) _level += Math.Clamp(t - _level, -dt / TimerCatchUpSeconds, dt / TimerCatchUpSeconds);
            else _level += active ? dt / FreezeSeconds : -dt / ThawSeconds;
            _preview += previewing ? dt / PreviewFreezeSeconds : -dt / PreviewThawSeconds;
        }
        _level = Math.Clamp(_level, 0, 1);
        _preview = Math.Clamp(_preview, 0, 1);
    }

    // Focus freezes the pod from bare to solid; the break thaws it again.
    public static double? TimerLevel(PomodoroState s, DateTimeOffset now) => s.Phase switch
    {
        PomodoroPhase.Focus => 1 - PomodoroEngine.FractionRemaining(s, now),
        PomodoroPhase.Break => PomodoroEngine.FractionRemaining(s, now),
        PomodoroPhase.AwaitingFocus => 0,
        _ => null
    };
}
