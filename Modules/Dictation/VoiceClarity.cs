using System;
using System.Collections.Generic;

namespace AgyPet.Modules.Dictation;

// How far the voice stands out from the background, over a whole dictation. Too faint a voice doesn't always come out as nothing:
// the model can make up sentences. A normal voice at a laptop's own microphone is only 3 to 6 times the background here, because
// a sentence without pauses has little background in it to compare with, and comes out right. With noise added to those and to
// clean clips, mistakes got common below 2 times. A long reading under heavy hiss already went wrong at 3 to 4 times, but those
// can't be told from a normal voice by loudness, and holding back what was right is worse.
public sealed class VoiceClarity
{
    public const double Needed = 2;
    // Shorter ones can't be judged: there is no background in them to compare with.
    public const double ShortestSeconds = 3, WarnAfterSeconds = 1;
    private const double FrameSeconds = SpeechGate.FrameSamples / (double)SpeechGate.SampleRate;
    private const int Window = (int)(6 / FrameSeconds), Shortest = (int)(ShortestSeconds / FrameSeconds), Every = 8;
    private const float DigitalSilence = 0.0002f;

    private readonly List<float> _levels = new();
    private double _sum;
    private int _inFrame, _faintSince = -1;
    private float _loudest; // the voice in the clearest few seconds so far, so long silences don't count against it

    // Right now: worth telling someone who is still talking.
    public bool IsFaint { get; private set; }

    // How many times louder the voice is than the background.
    public float Times => _levels.Count == 0 ? 0 : Math.Max(_loudest, Loud()) / Background();

    // For the whole recording, once it has ended.
    public bool WasTooFaint => _levels.Count >= Shortest && Times < Needed;

    public void Reset() { _levels.Clear(); _sum = 0; _inFrame = 0; _loudest = 0; _faintSince = -1; IsFaint = false; }

    public void Add(ReadOnlySpan<float> samples)
    {
        foreach (float s in samples)
        {
            _sum += s * s;
            if (++_inFrame < SpeechGate.FrameSamples) continue;
            _levels.Add((float)Math.Sqrt(_sum / SpeechGate.FrameSamples));
            _sum = 0;
            _inFrame = 0;
            if (_levels.Count % Every == 0 && _levels.Count >= Shortest) Judge();
        }
    }

    private void Judge()
    {
        float quiet = Background(), loud = Loud();
        _loudest = Math.Max(_loudest, loud);
        // Someone who was clear a moment ago and pauses to think isn't faint, and neither is a flat hum.
        bool faint = loud < quiet * Needed && loud > quiet * 1.6f && loud > _loudest * 0.25f;
        if (!faint) { _faintSince = -1; IsFaint = false; return; }
        if (_faintSince < 0) _faintSince = _levels.Count;
        IsFaint = (_levels.Count - _faintSince) * FrameSeconds >= WarnAfterSeconds;
    }

    private float Background() => Math.Max(DigitalSilence, At(_levels, 10));
    private float Loud() => At(_levels.GetRange(Math.Max(0, _levels.Count - Window), Math.Min(Window, _levels.Count)), 90);

    private static float At(List<float> levels, int percent)
    {
        var sorted = levels.ToArray();
        Array.Sort(sorted);
        return sorted[Math.Min(sorted.Length - 1, sorted.Length * percent / 100)];
    }
}
