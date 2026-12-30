using System.Windows.Media;

namespace AgyPet.Controls;

// The pod's one palette. Black content always sits on these colours, so each is at least 7:1 against black
// (PodSettingsTests checks it). A mod owns one colour; Orange, Green and Red mean the same in every mod.
// Antigravity's brand colours stay in its moving gradient only (AntigravityMeshPalettes.SlotColours).
public static class PodPalette
{
    // Neutrals.
    public static readonly Color White = Color.FromRgb(0xFF, 0xFF, 0xFF);
    public static readonly Color Paper = Color.FromRgb(0xED, 0xED, 0xED);      // idle, ready, nothing to say
    public static readonly Color Dim = Color.FromRgb(0x9A, 0x9A, 0x9A);        // switched off

    // Mods.
    public static readonly Color Sky = Color.FromRgb(0x8F, 0xD1, 0xF6);        // Music (and Calendar, Weather later)
    public static readonly Color Chartreuse = Color.FromRgb(0xCC, 0xFF, 0x00); // Downloads
    public static readonly Color Turquoise = Color.FromRgb(0x42, 0xE9, 0xD5);  // Screenshots
    public static readonly Color Canary = Color.FromRgb(0xFF, 0xEF, 0x00);     // Wi-Fi sign-in; "wait"
    public static readonly Color Blue = Color.FromRgb(0x5C, 0x9D, 0xFF);       // Antigravity

    public static readonly Color Pink = Color.FromRgb(0xFF, 0x9B, 0xE8);       // Dictation

    // Status, shared by every mod.
    public static readonly Color Orange = Color.FromRgb(0xFF, 0x67, 0x00);     // needs you; Pomodoro focus
    public static readonly Color Green = Color.FromRgb(0x0B, 0xDA, 0x51);      // done, connected, break
    public static readonly Color Red = Color.FromRgb(0xFF, 0x6B, 0x6B);        // a problem

    public static readonly (string Name, Color Color)[] All =
    {
        (nameof(White), White), (nameof(Paper), Paper), (nameof(Dim), Dim),
        (nameof(Sky), Sky), (nameof(Chartreuse), Chartreuse), (nameof(Turquoise), Turquoise),
        (nameof(Canary), Canary), (nameof(Blue), Blue), (nameof(Pink), Pink),
        (nameof(Orange), Orange), (nameof(Green), Green), (nameof(Red), Red),
    };
}
