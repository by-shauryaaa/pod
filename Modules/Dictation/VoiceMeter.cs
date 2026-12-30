using System;
using System.Collections.Generic;

namespace AgyPet.Modules.Dictation;

// Turns the microphone's loudness into how far the mouth opens, 0 to 1. It learns how loud this microphone's background and
// voice are, and remembers it for the next dictation, so a quiet microphone still opens the mouth. No Windows calls.
public sealed class VoiceMeter
{
    private const double LowestFloor = -62, HighestFloor = -32, LeastRange = 18, Margin = 6; // dB
    private readonly List<(double At, double Level)> _past = new();
    private double _floor = -55, _top = -28, _now = double.NegativeInfinity;

    public double Level { get; private set; }

    // loudness is the RMS of the latest moment. Times are in seconds. Calling it twice for one moment changes nothing.
    public void Update(double loudness, double now)
    {
        double dt = now - _now;
        if (dt <= 0) return;
        if (dt > 0.5) { Level = 0; _past.Clear(); dt = 1 / 60.0; } // a new dictation
        _now = now;
        double target = 0;
        if (loudness > 1e-5) // nothing at all means no sound has arrived yet
        {
            double db = 20 * Math.Log10(loudness);
            _floor = Math.Clamp(db < _floor ? _floor + (db - _floor) * Math.Min(1, dt * 10) : _floor + 2.5 * dt, LowestFloor, HighestFloor);
            _top = Math.Max(_floor + LeastRange, db > _top ? _top + (db - _top) * Math.Min(1, dt * 12) : _top - 1.5 * dt);
            target = Math.Clamp((db - _floor - Margin) / (_top - _floor - Margin), 0, 1);
        }
        Level += (target - Level) * (1 - Math.Pow(1 - (target > Level ? 0.45 : 0.22), dt * 60));
        _past.Add((now, Level));
        if (_past.Count > 400) _past.RemoveRange(0, 200);
    }

    public double Ago(double seconds)
    {
        for (int i = _past.Count - 1; i >= 0; i--) if (_past[i].At <= _now - seconds) return _past[i].Level;
        return 0;
    }
}
