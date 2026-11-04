using System.Windows;
using AgyPet.Config;

namespace AgyPet.Controls;

// Settings → Pod & tray → Animations. "Follow Windows" uses its "Animation effects" setting.
// Morphs are the pod changing shape (cards, AOD, drawer, expanding minis); decorative motion is the rest
// (the Antigravity gradient drift, the song-change slide). Reduced keeps morphs; Off makes everything instant.
public static class PodMotion
{
    public static AnimationMode Mode => SettingsService.Instance.CurrentConfig.AnimationMode;

    public static bool Morphs => Mode switch
    {
        AnimationMode.Off => false,
        AnimationMode.Reduced => true,
        _ => SystemParameters.ClientAreaAnimation
    };

    public static bool Decorative => Mode == AnimationMode.FollowWindows && SystemParameters.ClientAreaAnimation;
}
