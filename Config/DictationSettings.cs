using AgyPet.Modules.Dictation;

namespace AgyPet.Config;

public class DictationSettings
{
    public const string DefaultShortcut = "CapsLock";

    public bool Enabled { get; set; } = false;
    // Hold it to talk, or double-tap it to go hands-free.
    public string Shortcut { get; set; } = DefaultShortcut;
    public bool DoubleTap { get; set; } = true;
    // Optional: one press starts hands-free, one press stops.
    public string HandsFreeShortcut { get; set; } = "";
    public string Model { get; set; } = ModelStore.Parakeet.Id;

    public void Normalize()
    {
        Model = ModelStore.Get(Model).Id;
        if (!DictationShortcut.TryParse(Shortcut, out _, out _)) Shortcut = DefaultShortcut;
        if (!DictationShortcut.TryParse(HandsFreeShortcut, out _, out _) || HandsFreeShortcut == Shortcut) HandsFreeShortcut = "";
    }
}
