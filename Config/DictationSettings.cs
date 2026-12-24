using System.Text.Json.Serialization;
using AgyPet.Modules.Dictation;

namespace AgyPet.Config;

// How the card looks while you talk.
public enum DictationLook { BigMouth, Lines }

public class DictationSettings
{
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
        if (!System.Enum.IsDefined(Look)) Look = DictationLook.BigMouth;
        if (!DictationShortcut.TryParse(Shortcut, out _, out _)) Shortcut = DefaultShortcut;
        if (!DictationShortcut.TryParse(HandsFreeShortcut, out _, out _) || DictationShortcut.Clash(Shortcut, HandsFreeShortcut)) HandsFreeShortcut = "";
    }
}
