using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Models;
using AgyPet.Modules;

namespace AgyPet.Controls;

// Module authors choose a preset; content never determines the card's width.
public enum NormalPodSize
{
    Small,
    Medium,
    Large
}

public static class PodVisualSpec
{
    public const double ShellHeight = 46.0;
    public const double ShellCornerRadius = 23.0;
    public const double LauncherCornerRadius = 6.0;
    public const double LauncherCornerZone = 20.0;
    public const double LauncherRevealDelayMs = 100.0;
    public const double LauncherRadiusDurationMs = 150.0;
    // One rule for the whole pod: after the pointer leaves, expanded cards, minis, the drawer and a peeking AOD wait this long before going away (set in Settings → Pod & tray (default 1 s)).
    public static double PodLeaveDelayMs => AgyPet.Config.SettingsService.Instance.CurrentConfig.PodLeaveDelayMs;
    // Hovering this long expands a card or an expandable mini.
    public const double HoverExpandDelayMs = 180.0;
    public static double LauncherDismissDelayMs => PodLeaveDelayMs;
    public const double CardInsetX = 3.0;
    public const double CardInsetY = 3.0;

    public const double ShellWidthCollapsedIdle = 46.0;

    // Always-on display: a 32-high black shell of 26-high minis (docs/aod-plan.md, docs/standard-mods-plan.md).
    public const double AodShellHeight = 32.0;
    public const double AodInset = 3.0;
    public const double AodGap = 3.0;
    public const double MiniHeight = AodShellHeight - 2 * AodInset;
    public const double MiniWidth = 146.0;
    public const double MiniMaxWidth = 200.0;
    public const double MiniPaddingX = 8.0;
    public const double MiniIconSize = 16.0;
    public const double MiniIconGap = 4.0;
    public const double MiniFontSize = 12.0;
    public const double MiniLineHeight = 16.0;
    public const double MiniFramePadding = 8.0;
    public const double MiniFrameGap = 6.0;
    public const double MiniRowRadius = 6.0;
    public const double MiniRowPadding = 4.0;
    public const double MiniRowHeight = 37.0;
    public const double MiniButtonHeight = 24.0;
    public const double AodPeekUnvisitedMs = 5000.0;
    public static double AodPeekAfterLeaveMs => PodLeaveDelayMs;
    // Half-width of the top-edge strip around the pod's centre that triggers a peek.
    public const double AodEdgeBandHalfWidth = 100.0;

    // Colour tokens (§1.6).
    public static readonly Color Turquoise = Color.FromRgb(0x42, 0xE9, 0xD5);
    public static readonly Color Chartreuse = Color.FromRgb(0xCC, 0xFF, 0x00);
    public static readonly Color White = Color.FromRgb(0xFF, 0xFF, 0xFF);
    public static readonly Color TransparentBlackBox = Color.FromArgb(41, 0, 0, 0);
    public static readonly Color Canary = Color.FromRgb(0xFF, 0xEF, 0x00);    // Wi-Fi: sign-in needed / not connected
    public static readonly Color Malachite = Color.FromRgb(0x0B, 0xDA, 0x51); // Wi-Fi connected; Pomodoro break
    public static readonly Color PodOrange = Color.FromRgb(0xFF, 0x67, 0x00); // Pomodoro focus

    // The shell's two white 16 × 16 buttons: expand_content at the far left (the full-screen clock) and
    // more_horiz at the far right (the All modules drawer). The shell pads 8 on each side, 3 top and bottom.
    public const double AodButtonSize = 16.0;
    public const double AodPaddingX = 8.0;
    // Where the first mini starts: 8 + 16 + 3.
    public const double AodMinisLeft = AodPaddingX + AodButtonSize + AodGap;
    // Everything in the shell besides the minis and the gaps between them: 8 + 16 + 3 + 3 + 16 + 8.
    public const double AodChromeWidth = 2 * (AodPaddingX + AodButtonSize + AodGap);

    public static double GetAodShellWidth(int minis) =>
        minis <= 0 ? 0.0 : minis * MiniWidth + (minis - 1) * AodGap + AodChromeWidth;

    public static double GetAodShellWidth(System.Collections.Generic.IEnumerable<double> miniWidths)
    {
        double sum = 0;
        int count = 0;
        foreach (double w in miniWidths)
        {
            if (w <= 0) continue;
            sum += w;
            count++;
        }
        return count <= 0 ? 0.0 : sum + (count - 1) * AodGap + AodChromeWidth;
    }
    public const double ShellWidthDefault = CardWidthDefault + 2 * CardInsetX;

    public const double CardWidthCollapsedIdle = 40.0;
    public const double CardWidthSmall = 100.0;
    public const double CardWidthMedium = 150.0;
    public const double CardWidthLarge = 200.0;
    public const double CardWidthDefault = CardWidthLarge;
    public const double CardCornerRadius = 20.0;
    public const double ModuleIconSize = 24.0;
    public const double HeaderIconGap = 8.0;
    public const double SectionGap = 6.0;
    public const double ButtonGap = 4.0;
    public const double ButtonHeight = 24.0;
    public const double ButtonCornerRadius = 12.0;
    public const double DetailCornerRadius = 8.0;
    public const double BodyFontSize = 10.0;
    public const double TitleFontSize = 12.0;
    public const double CommandFontSize = 8.0;
    public const double BodyLineHeight = 13.0;
    public const double TitleLineHeight = 16.0;
    public const double CommandLineHeight = 10.0;
    public static Thickness CollapsedPadding => new(8, 5, 8, 5);
    public static Thickness ExpandedPadding => new(8, 5, 8, 8);
    public static Thickness SectionMargin => new(0, 0, 0, SectionGap);
    public static Thickness SectionTopMargin => new(0, SectionGap, 0, 0);
    public static CornerRadius ShellCorners => new(ShellCornerRadius);
    public static CornerRadius CardCorners => new(CardCornerRadius);
    public static CornerRadius ButtonCorners => new(ButtonCornerRadius);
    public static GridLength ModuleIconColumn => new(ModuleIconSize);
    public static GridLength HeaderGapColumn => new(HeaderIconGap);
    public static GridLength ButtonGapColumn => new(ButtonGap);

    public const double CardHeightCollapsed = 40.0;
    // Header (26), title (16), one section gap (6), and padding (5 + 8).
    // Detail rows/actions add their measured height; Figma's 186 is example content.
    public const double CardHeightExpandedMinimum = 61.0;

    public static double GetNormalCardWidth(NormalPodSize size) => size switch
    {
        NormalPodSize.Small => CardWidthSmall,
        NormalPodSize.Medium => CardWidthMedium,
        NormalPodSize.Large => CardWidthLarge,
        _ => throw new ArgumentOutOfRangeException(nameof(size))
    };

    public static double GetNormalShellWidth(NormalPodSize size) =>
        GetNormalCardWidth(size) + 2 * CardInsetX;

    // Black shell visible between side-by-side module cards; equal to the shell inset.
    public const double CardGap = 3.0;

    public static double GetCardWidth(CardVisibility visibility, NormalPodSize size) => visibility switch
    {
        CardVisibility.Hidden => 0.0,
        CardVisibility.Compact => CardWidthCollapsedIdle,
        _ => GetNormalCardWidth(size)
    };

    // Antigravity's semantic state palette.
    public static Color GetCardColor(PetState state) => state switch
    {
        PetState.Ready => AntigravityMeshPalettes.ReadyGrey,
        PetState.Working => AntigravityMeshPalettes.Blue,
        PetState.QuotaReached => AntigravityMeshPalettes.Pink,
        PetState.Error => AntigravityMeshPalettes.Red,
        PetState.Done => AntigravityMeshPalettes.Green,
        PetState.NeedsApproval => AntigravityMeshPalettes.Orange,
        _ => AntigravityMeshPalettes.ReadyGrey
    };
}
