using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using AgyPet.Modules.Dictation;

namespace AgyPet.Config;

// How the card looks while you talk.
public enum DictationLook { BigMouth, Lines }

// "When it hears From, write To."
public sealed record DictationReplacement(string From, string To);

public class DictationSettings
{
    public const int MostWords = 200, LongestWord = 60, LongestReplacement = 500;
    public const string DefaultShortcut = "CapsLock";

    public bool Enabled { get; set; } = false;
    // Hold it to talk, or double-tap it to go hands-free.
    public string Shortcut { get; set; } = DefaultShortcut;
    public bool DoubleTap { get; set; } = true;
    // Optional: one press starts hands-free, one press stops.
    public string HandsFreeShortcut { get; set; } = "";
    // Pause what is playing while you dictate, and play it again afterwards.
    public bool PauseMusic { get; set; } = true;
    // Which microphone to listen to, by Windows' id. Empty: whichever one Windows uses.
    public string Microphone { get; set; } = "";
    // Leave the shortcut to the app in front while it fills the screen. In games that is always so.
    public bool OffInFullScreen { get; set; } = false;
    // Keep the speech model in memory all the time instead of dropping it when unused.
    public bool KeepReady { get; set; } = false;
    // Leave out "uh" and "um", and words said twice by accident.
    public bool TidyUp { get; set; } = true;
    // Names and terms to spell your way, also when they were misheard a little (TextFixes).
    public List<string> Words { get; set; } = new();
    public List<DictationReplacement> Replacements { get; set; } = new();
    // Words that couldn't be typed go to the clipboard. Off, the card offers to copy them.
    public bool CopyUnpasted { get; set; } = true;
    // The drawer lists the last few dictations, only in memory. Off keeps only the last one.
    public bool KeepRecent { get; set; } = true;
    // Developer mode only: the last few dictations stay on this PC as sound and text (Recordings).
    public bool KeepRecordings { get; set; } = false;
    public DictationLook Look { get; set; } = DictationLook.BigMouth;
    // Saved under a new name since Cohere became the default, so configs that hold the old default move over too.
    [JsonPropertyName("SpeechModel")]
    public string Model { get; set; } = ModelStore.Cohere.Id;

    public void Normalize()
    {
        Model = ModelStore.Get(Model).Id;
        Microphone ??= "";
        Words = (Words ?? new()).Select(w => w?.Trim() ?? "").Where(w => w.Length <= LongestWord && TextFixes.Split(w).Length > 0)
            .DistinctBy(w => w, StringComparer.OrdinalIgnoreCase).Take(MostWords).ToList();
        Replacements = (Replacements ?? new()).Where(r => r?.From != null && r.To != null).Select(r => new DictationReplacement(r.From.Trim(), r.To.Trim()))
            .Where(r => r.From.Length <= LongestWord && r.To.Length is > 0 and <= LongestReplacement && TextFixes.Split(r.From).Length > 0)
            .DistinctBy(r => string.Join(" ", TextFixes.Split(r.From))).Take(MostWords).ToList();
        if (!System.Enum.IsDefined(Look)) Look = DictationLook.BigMouth;
        if (!DictationShortcut.TryParse(Shortcut, out _, out _)) Shortcut = DefaultShortcut;
        if (!DictationShortcut.TryParse(HandsFreeShortcut, out _, out _) || DictationShortcut.Clash(Shortcut, HandsFreeShortcut)) HandsFreeShortcut = "";
    }
}
