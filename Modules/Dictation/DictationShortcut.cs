using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace AgyPet.Modules.Dictation;

[Flags]
public enum KeyMods { None = 0, Ctrl = 1, Alt = 2, Shift = 4, Win = 8 }

// A dictation shortcut: a spare key by itself, two or three modifiers together, or modifiers plus a key.
// Key is a Windows virtual key code, or 0 when the shortcut is only modifiers.
public sealed record DictationShortcut(KeyMods Mods, int Key)
{
    public const int MaxKeys = 3;
    public const int CapsLockKey = 0x14, EscapeKey = 0x1B;

    private static readonly HashSet<Key> SpareKeys = Enumerable.Range((int)System.Windows.Input.Key.F1, 24).Select(k => (Key)k)
        .Except(new[] { System.Windows.Input.Key.F5, System.Windows.Input.Key.F11 })
        .Concat(new[] { System.Windows.Input.Key.CapsLock, System.Windows.Input.Key.Pause, System.Windows.Input.Key.Scroll, System.Windows.Input.Key.Insert })
        .ToHashSet();

    // Shortcuts nearly every app uses. Taking them over would break copy, paste, tabs and so on.
    private const string CommonCtrlKeys = "ABCDFGHIKLNOPRSTUVWXYZ";

    public bool IsCapsLock => Mods == KeyMods.None && Key == CapsLockKey;

    public static bool TryParse(string? text, out DictationShortcut shortcut, out string? error)
    {
        shortcut = new DictationShortcut(KeyMods.None, 0);
        error = "Press a shortcut";
        if (string.IsNullOrWhiteSpace(text)) return false;
        var mods = KeyMods.None;
        Key key = System.Windows.Input.Key.None;
        foreach (string part in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            KeyMods mod = part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => KeyMods.Ctrl, "alt" => KeyMods.Alt, "shift" => KeyMods.Shift, "win" or "windows" => KeyMods.Win, _ => KeyMods.None
            };
            if (mod != KeyMods.None) { mods |= mod; continue; }
            if (key != System.Windows.Input.Key.None || int.TryParse(part, out _) || !Enum.TryParse(part, true, out key)) { error = "Not a shortcut pod can use"; return false; }
        }
        error = Refusal(mods, key);
        if (error != null) return false;
        shortcut = new DictationShortcut(mods, key == System.Windows.Input.Key.None ? 0 : KeyInterop.VirtualKeyFromKey(key));
        return true;
    }

    private static string? Refusal(KeyMods mods, Key key)
    {
        int modCount = System.Numerics.BitOperations.PopCount((uint)mods);
        if (key == System.Windows.Input.Key.None)
            return modCount switch { 0 => "Press a shortcut", 1 => "Add another key", <= MaxKeys => null, _ => "Use 3 keys or fewer" };
        if (key is System.Windows.Input.Key.Escape) return "Esc cancels dictation";
        if (modCount == 0) return SpareKeys.Contains(key) ? null : "Add Ctrl, Alt or Shift";
        if (modCount + 1 > MaxKeys) return "Use 3 keys or fewer";
        if (mods == KeyMods.Win || key is System.Windows.Input.Key.Delete && mods == (KeyMods.Ctrl | KeyMods.Alt)) return "Windows uses that one";
        if (mods == KeyMods.Shift && !SpareKeys.Contains(key)) return "Add Ctrl or Alt";
        if (mods == KeyMods.Shift && key is System.Windows.Input.Key.CapsLock) return "That one switches capitals";
        if (mods == KeyMods.Alt && key is System.Windows.Input.Key.Tab or System.Windows.Input.Key.F4 or System.Windows.Input.Key.Space or System.Windows.Input.Key.Left or System.Windows.Input.Key.Right) return "Windows uses that one";
        if (mods == KeyMods.Ctrl && key.ToString() is { Length: 1 } letter && CommonCtrlKeys.Contains(letter)) return "Most apps use that one";
        return null;
    }

    // Two shortcuts that would set each other off: the same one, or only modifiers that are also part of the other.
    public static bool Clash(string first, string second) =>
        TryParse(first, out var a, out _) && TryParse(second, out var b, out _) && (a == b || StartsWith(a, b) || StartsWith(b, a));

    private static bool StartsWith(DictationShortcut all, DictationShortcut part) => part.Key == 0 && (all.Mods & part.Mods) == part.Mods;

    // As it's printed on a keyboard: "Caps Lock", "Ctrl + Shift + Space".
    public string Display
    {
        get
        {
            string[] parts = ToString().Split('+');
            if (Key != 0) parts[^1] = KeyName(KeyInterop.KeyFromVirtualKey(Key));
            return string.Join(" + ", parts);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint MapVirtualKeyW(uint code, uint kind);

    private string KeyName(Key key)
    {
        string name = key switch
        {
            System.Windows.Input.Key.CapsLock => "Caps Lock", System.Windows.Input.Key.Scroll => "Scroll Lock", System.Windows.Input.Key.Return => "Enter",
            System.Windows.Input.Key.Back => "Backspace", System.Windows.Input.Key.PageUp => "Page Up", System.Windows.Input.Key.PageDown => "Page Down",
            >= System.Windows.Input.Key.D0 and <= System.Windows.Input.Key.D9 => ((int)key - (int)System.Windows.Input.Key.D0).ToString(),
            _ => key.ToString()
        };
        // Punctuation is named after a US keyboard, so ask what this keyboard prints on it.
        return name.StartsWith("Oem") && (MapVirtualKeyW((uint)Key, 2) & 0xFFFF) is > 32 and var symbol ? ((char)symbol).ToString() : name;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Mods.HasFlag(KeyMods.Ctrl)) parts.Add("Ctrl");
        if (Mods.HasFlag(KeyMods.Alt)) parts.Add("Alt");
        if (Mods.HasFlag(KeyMods.Shift)) parts.Add("Shift");
        if (Mods.HasFlag(KeyMods.Win)) parts.Add("Win");
        if (Key != 0) parts.Add(IsKey(System.Windows.Input.Key.CapsLock) ? "CapsLock" : KeyInterop.KeyFromVirtualKey(Key).ToString());
        return string.Join("+", parts);
        bool IsKey(Key k) => Key == KeyInterop.VirtualKeyFromKey(k);
    }
}

// Follows the keys while Settings asks for a new shortcut. It ends when the first of them is let go. Pure, like ShortcutMatcher.
public sealed class ShortcutRecorder
{
    private readonly HashSet<int> _down = new();
    private KeyMods _mods;
    private int _key;
    private bool _fixed;

    public bool IsCancelled { get; private set; }
    // Every key is up again, so the keyboard can go back to normal.
    public bool IsOver => (_fixed || IsCancelled) && _down.Count == 0;
    public DictationShortcut Pressed => new(_mods, _key);
    public bool IsChosen => _fixed && !IsCancelled;

    // True: nobody else gets the key.
    public bool Handle(int vk, bool down)
    {
        if (!down)
        {
            // A key that was already down, such as the Enter that pressed the button.
            if (!_down.Remove(vk)) return false;
            _fixed = true;
            return true;
        }
        if (!_down.Add(vk) || _fixed || IsCancelled) return true;
        if (vk == DictationShortcut.EscapeKey && _down.Count == 1) IsCancelled = true;
        else if (ShortcutMatcher.ModOf(vk) is not KeyMods.None and var mod) _mods |= mod;
        else _key = vk;
        return true;
    }
}

public enum KeySignal { None, Press, Release, Interrupt }

// Swallow: the app in front doesn't get the key. Mask: Windows needs a harmless key press so it doesn't open Start or a menu bar.
public readonly record struct KeyVerdict(bool Swallow, KeySignal Signal, bool Mask = false);

// Recognises one shortcut in the stream of key events. Pure, so every rule can be tested without a keyboard.
public sealed class ShortcutMatcher
{
    private readonly DictationShortcut _shortcut;
    private bool _held, _swallowUp, _passing;

    public ShortcutMatcher(DictationShortcut shortcut) { _shortcut = shortcut; }

    public static KeyMods ModOf(int vk) => vk switch
    {
        0x11 or 0xA2 or 0xA3 => KeyMods.Ctrl, 0x12 or 0xA4 or 0xA5 => KeyMods.Alt,
        0x10 or 0xA0 or 0xA1 => KeyMods.Shift, 0x5B or 0x5C => KeyMods.Win, _ => KeyMods.None
    };

    // before: the modifiers held just before this event. standAside: asked on a press, true leaves it to the app in front.
    public KeyVerdict Handle(int vk, bool down, KeyMods before, Func<bool>? standAside = null)
    {
        KeyMods mod = ModOf(vk);
        return _shortcut.Key == 0 ? HandleModifiersOnly(mod, down, before, standAside) : HandleWithKey(vk, mod, down, before, standAside);
    }

    private KeyVerdict HandleWithKey(int vk, KeyMods mod, bool down, KeyMods before, Func<bool>? standAside)
    {
        if (vk == _shortcut.Key)
        {
            if (down)
            {
                if (_held || _swallowUp) return new(true, KeySignal.None); // auto-repeat
                if (_passing || before != _shortcut.Mods || standAside?.Invoke() == true) { _passing = true; return default; }
                _held = true;
                return new(true, KeySignal.Press, NeedsMask);
            }
            if (_held) { _held = false; return new(true, KeySignal.Release); }
            if (_swallowUp) { _swallowUp = false; return new(true, KeySignal.None); }
            _passing = false;
            return default;
        }
        // Letting go of any part of the shortcut lets go of it. The key's own release still has to be swallowed.
        if (_held && !down && mod != KeyMods.None && _shortcut.Mods.HasFlag(mod))
        {
            _held = false;
            _swallowUp = true;
            return new(false, KeySignal.Release);
        }
        return default;
    }

    private KeyVerdict HandleModifiersOnly(KeyMods mod, bool down, KeyMods before, Func<bool>? standAside)
    {
        if (_held)
        {
            if (down && (mod == KeyMods.None || !_shortcut.Mods.HasFlag(mod))) { _held = false; return new(false, KeySignal.Interrupt); }
            if (!down && mod != KeyMods.None) { _held = false; return new(false, KeySignal.Release); }
            return default;
        }
        // Only the press that completes the set counts, so leftovers from another shortcut don't.
        if (down && mod != KeyMods.None && before != _shortcut.Mods && (before | mod) == _shortcut.Mods && standAside?.Invoke() != true)
        {
            _held = true;
            return new(false, KeySignal.Press, NeedsMask);
        }
        return default;
    }

    private bool NeedsMask => (_shortcut.Mods & (KeyMods.Alt | KeyMods.Win)) != 0;
}
