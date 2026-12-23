using System;
using System.Collections.Generic;

namespace AgyPet.Modules.Dictation;

// Tells speech from quiet, only by comparing parts of a recording with each other: microphones differ too much in
// volume for fixed levels. It never decides that quiet speech is silence; when unsure, the model gets to listen.
public sealed class SpeechGate
{
    public const int SampleRate = 16000, FrameSamples = 480; // 30 ms
    private const float DigitalSilence = 0.0002f;
    // A recording is only cut at a long pause, and only once there is a lot of it: "to" and "two" need the words around them.
    public const double SplitAfterSeconds = 15, SplitPauseSeconds = 1;
    // Someone who never pauses still can't grow one piece forever, because long pieces get slow and use a lot of memory.
    public const double ForceSplitSeconds = 60, ForcePauseSeconds = 0.2;

    private readonly List<float> _levels = new();
    private double _sum;
    private float _speechLevel; // how loud speech was in the parts already cut off
    private int _inFrame;

    public float Level => _levels.Count > 0 ? _levels[^1] : 0;

    // How many times louder the voice is than the background. Under about 4, words start to go wrong.
    public float Clarity { get { if (_levels.Count == 0) return 0; var (quiet, loud) = Range(); return loud / Math.Max(quiet, DigitalSilence); } }

    public void Add(ReadOnlySpan<float> samples)
    {
        foreach (float s in samples)
        {
            _sum += s * s;
            if (++_inFrame < FrameSamples) continue;
            _levels.Add((float)Math.Sqrt(_sum / FrameSamples));
            _sum = 0;
            _inFrame = 0;
        }
    }

    public void Reset() { _levels.Clear(); _sum = 0; _inFrame = 0; _speechLevel = 0; }

    // False only when there is clearly nothing: no signal, or a flat hum.
    public bool MayHaveSpeech()
    {
        if (_levels.Count == 0) return false;
        var (quiet, loud) = Range();
        return loud > DigitalSilence && loud > quiet * 1.6f && loud > _speechLevel * 0.12f;
    }

    // Seconds since something louder than the background was heard, or null if it hasn't been since the last cut.
    public double? QuietSeconds()
    {
        if (!MayHaveSpeech()) return null;
        float limit = QuietLimit();
        int i = _levels.Count - 1;
        while (i >= 0 && _levels[i] <= limit) i--;
        return (_levels.Count - 1 - i) * FrameSamples / (double)SampleRate;
    }

    // Where to cut the recording so far, in samples from its start, or 0 to keep listening.
    public int FindSplit()
    {
        double seconds = _levels.Count * FrameSamples / (double)SampleRate;
        if (seconds < SplitAfterSeconds) return 0;
        bool force = seconds >= ForceSplitSeconds;
        int need = (int)((force ? ForcePauseSeconds : SplitPauseSeconds) * SampleRate / FrameSamples);
        float limit = QuietLimit();
        int earliest = (int)(SplitAfterSeconds / 2 * SampleRate / FrameSamples), run = 0, bestEnd = -1, best = 0;
        for (int i = 0; i < _levels.Count; i++)
        {
            run = _levels[i] <= limit ? run + 1 : 0;
            if (run >= need && i >= earliest && run >= best) { best = run; bestEnd = i; }
        }
        if (bestEnd >= 0) return (bestEnd - best / 2) * FrameSamples; // the middle of the longest pause
        if (!force) return 0;
        // No pause at all: cut at the quietest moment of the last part.
        int quietest = _levels.Count - 1;
        for (int i = _levels.Count / 2; i < _levels.Count; i++) if (_levels[i] < _levels[quietest]) quietest = i;
        return quietest * FrameSamples;
    }

    // Forgets everything before a cut returned by FindSplit. False if that part was only quiet.
    public bool CutAt(int samples)
    {
        int frames = Math.Min(samples / FrameSamples, _levels.Count);
        var rest = _levels.GetRange(frames, _levels.Count - frames);
        _levels.RemoveRange(frames, _levels.Count - frames);
        bool speech = MayHaveSpeech();
        if (speech) _speechLevel = Math.Max(_speechLevel, Range().Loud);
        _levels.Clear();
        _levels.AddRange(rest);
        return speech;
    }

    private float QuietLimit()
    {
        if (_levels.Count == 0) return 0;
        var (quiet, loud) = Range();
        return Math.Max(DigitalSilence, quiet + (Math.Max(loud, _speechLevel) - quiet) * 0.12f);
    }

    private (float Quiet, float Loud) Range()
    {
        var sorted = _levels.ToArray();
        Array.Sort(sorted);
        return (sorted[sorted.Length / 10], sorted[Math.Min(sorted.Length - 1, sorted.Length * 95 / 100)]);
    }
}
