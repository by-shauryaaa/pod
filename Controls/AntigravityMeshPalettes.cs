using System;
using System.Windows.Media;
using AgyPet.Models;

namespace AgyPet.Controls;

public sealed record MeshBlob(
    double CentreX, double CentreY,
    double RadiusX, double RadiusY,
    double AmplitudeX, double AmplitudeY,
    double PeriodX, double PeriodY,
    double PhaseX, double PhaseY);

public sealed record MeshPalette(Color Base, double S1, double S2, double S3, double S4, double S5, bool Moves)
{
    public double Opacity(int index) => index switch
    {
        0 => S1,
        1 => S2,
        2 => S3,
        3 => S4,
        4 => S5,
        _ => 0.0
    };
}

public static class AntigravityMeshPalettes
{
    // Tokens from §3.1, sampled from the owner's reference gradient (26 October 2026).
    public static readonly Color Blue = Color.FromRgb(50, 133, 254);       // #3285FE
    public static readonly Color Pink = Color.FromRgb(237, 96, 169);       // #ED60A9
    public static readonly Color Red = Color.FromRgb(246, 80, 100);        // #F65064
    public static readonly Color Green = Color.FromRgb(78, 196, 103);      // #4EC467
    public static readonly Color Orange = Color.FromRgb(250, 120, 24);     // #FA7818
    public static readonly Color Yellow = Color.FromRgb(244, 185, 21);     // #F4B915
    public static readonly Color ReadyGrey = Color.FromRgb(237, 237, 237); // #EDEDED

    public const double FaintOpacity = 0.45;
    // The blue blob is the largest and the most saturated; at FaintOpacity it turns red and
    // orange bases purple, so it stays fainter than the others.
    public const double FaintBlueOpacity = 0.20;

    public static readonly Color[] SlotColours = [Orange, Yellow, Green, Pink, Blue];

    public static readonly MeshPalette Working = new(Blue, 1.00, 0.95, 0.85, 0.85, 0.00, true);
    public static readonly MeshPalette Approval = new(Orange, 1.00, FaintOpacity, FaintOpacity, FaintOpacity, FaintBlueOpacity, false);
    public static readonly MeshPalette Done = new(Green, FaintOpacity, FaintOpacity, 1.00, FaintOpacity, FaintBlueOpacity, false);
    // Red has no slot of its own: in Working it appears where orange meets pink.
    public static readonly MeshPalette Error = new(Red, FaintOpacity, FaintOpacity, FaintOpacity, FaintOpacity, FaintBlueOpacity, false);
    public static readonly MeshPalette Quota = new(Pink, FaintOpacity, FaintOpacity, FaintOpacity, 1.00, FaintBlueOpacity, false);
    public static readonly MeshPalette Ready = new(ReadyGrey, 0.0, 0.0, 0.0, 0.0, 0.0, false);

    public static MeshPalette For(PetState state) => state switch
    {
        PetState.Working => Working,
        PetState.NeedsApproval => Approval,
        PetState.Done => Done,
        PetState.Error => Error,
        PetState.QuotaReached => Quota,
        PetState.Ready => Ready,
        _ => Ready
    };

    // Centres and drift are fractions of the surface's width (x) and height (y). Radius X is a
    // fraction of the width and radius Y of the height, so the layout stretches with the card
    // and still fills it when the card expands to several times the Normal height.
    public static readonly MeshBlob[] Blobs =
    [
        // S1: Orange, top-left (meets S4 down the left edge as the reference's coral red)
        new MeshBlob(0.02, 0.20, 0.34, 1.20, 0.06, 0.25, 11.0, 7.0, 0.0, 1.3),
        // S2: Yellow, top, a quarter across
        new MeshBlob(0.24, 0.02, 0.26, 0.90, 0.10, 0.20, 13.0, 9.0, 2.1, 0.4),
        // S3: Green, top, nearly halfway
        new MeshBlob(0.46, 0.02, 0.26, 0.90, 0.10, 0.20, 15.5, 10.0, 4.0, 2.6),
        // S4: Pink, bottom-left
        new MeshBlob(0.06, 0.98, 0.30, 1.00, 0.06, 0.20, 17.0, 8.5, 1.0, 3.7),
        // S5: Blue, right half
        new MeshBlob(0.80, 0.85, 0.40, 1.40, 0.08, 0.20, 19.0, 12.0, 5.2, 0.9)
    ];
}
