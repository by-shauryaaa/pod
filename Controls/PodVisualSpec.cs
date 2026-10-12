using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Models;

namespace AgyPet.Controls;

public static class PodVisualSpec
{
    public const double ShellHeight = 46.0;
    public const double ShellCornerRadius = 10.0;
    public const double CardInsetX = 3.0;
    public const double CardInsetY = 3.0;

    public const double ShellWidthCollapsedIdle = 46.0;
    public const double ShellWidthDefault = 246.0;

    public const double CardWidthCollapsedIdle = 40.0;
    public const double CardWidthDefault = 240.0;

    public const double CardHeightCollapsed = 40.0;
    public const double CardHeightWorkingHover = 105.0;
    public const double CardHeightQuotaHover = 72.0;
    public const double CardHeightApprovalShort = 106.0;
    public const double CardHeightApprovalTruncated = 141.0;
    public const double CardHeightErrorHover = 105.0;
    public const double CardHeightSuccessHover = 105.0;

    public static double GetShellWidth(PetState state, bool isExpanded)
    {
        if (state == PetState.Ready && !isExpanded) return ShellWidthCollapsedIdle;
        return ShellWidthDefault;
    }

    public static double GetCardWidth(PetState state, bool isExpanded)
    {
        if (state == PetState.Ready && !isExpanded) return CardWidthCollapsedIdle;
        return CardWidthDefault;
    }

    public static double GetCardBaseHeight(PetState state, bool isExpanded, bool isTruncatedApproval = false)
    {
        if (state == PetState.NeedsApproval)
        {
            return isTruncatedApproval ? CardHeightApprovalTruncated : CardHeightApprovalShort;
        }

        if (!isExpanded) return CardHeightCollapsed;

        return state switch
        {
            PetState.Working => CardHeightWorkingHover,
            PetState.QuotaReached => CardHeightQuotaHover,
            PetState.Error => CardHeightErrorHover,
            PetState.Done => CardHeightSuccessHover,
            PetState.Ready => CardHeightCollapsed,
            _ => CardHeightWorkingHover
        };
    }

    public static CornerRadius GetCardCornerRadius(PetState state, bool isExpanded)
    {
        if (state == PetState.NeedsApproval || isExpanded)
        {
            return new CornerRadius(8, 8, 16, 16);
        }
        return new CornerRadius(8);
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

