using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Models;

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
    public const double CardInsetX = 3.0;
    public const double CardInsetY = 3.0;

    public const double ShellWidthCollapsedIdle = 46.0;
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

    public static double GetShellWidth(PetState state, bool isExpanded, NormalPodSize size = NormalPodSize.Large)
    {
        if (state == PetState.Ready && !isExpanded) return ShellWidthCollapsedIdle;
        return GetNormalShellWidth(size);
    }

    public static double GetCardWidth(PetState state, bool isExpanded, NormalPodSize size = NormalPodSize.Large)
    {
        if (state == PetState.Ready && !isExpanded) return CardWidthCollapsedIdle;
        return GetNormalCardWidth(size);
    }

    public static double GetCardBaseHeight(PetState state, bool isExpanded, bool isTruncatedApproval = false)
    {
        if (state == PetState.NeedsApproval) return CardHeightExpandedMinimum;
        return isExpanded && state != PetState.Ready
            ? CardHeightExpandedMinimum
            : CardHeightCollapsed;
    }

    public static CornerRadius GetCardCornerRadius(PetState state, bool isExpanded)
    {
        return CardCorners;
    }

    public static Color GetCardColor(PetState state) => state switch
    {
        PetState.Ready => Color.FromRgb(237, 237, 237),        // #EDEDED
        PetState.Working => Color.FromRgb(152, 199, 243),      // #98C7F3
        PetState.QuotaReached => Color.FromRgb(243, 147, 193), // #F393C1
        PetState.Error => Color.FromRgb(243, 90, 93),          // #F35A5D
        PetState.Done => Color.FromRgb(45, 198, 107),          // #2DC66B
        PetState.NeedsApproval => Color.FromRgb(243, 128, 64), // #F38040
        _ => Color.FromRgb(237, 237, 237)
    };
}

