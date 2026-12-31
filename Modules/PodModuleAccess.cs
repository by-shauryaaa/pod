using System.Windows;
using System.Windows.Media;
using AgyPet.Controls;

namespace AgyPet.Modules;

// A card module with a circle in the All modules drawer. The circle opens the mod's own card while there is
// something going on, and its home state otherwise. Opening it never changes the mod's automatic card.
public interface IPodModuleAccess
{
    Geometry LauncherIcon { get; }
    Color LauncherColor { get; }
    MeshPalette? LauncherMesh => null;
    // In place of LauncherColor, for a circle that's more than one colour.
    Brush? LauncherBrush => null;
    // Whether the icon stays on the stretched pill of DrawerCard until it's opened, as it does with a home state.
    bool KeepsIcon => false;
    // Whether the drawer writes its title in Allo, moving when it changes. For now only the mods whose drawer card has been redesigned.
    bool MovingTitle => false;

    // The card to open instead of the home state, or null when nothing is going on.
    CardPresentation? DrawerCard => LiveCard((IPodCardModule)this);
    FrameworkElement CreateDrawerCard() => ((IPodCardModule)this).CreateContentView();
    void ApplyDrawerCard(FrameworkElement view, bool expanded) { }

    // Required unless DrawerCard always has a card. Read only while the circle is stretched or open.
    DrawerHome? Home => null;
    void HomeClicked() { }

    // Open in the drawer counts as being looked at, like hovering the automatic card.
    void SetDrawerOpen(bool open) { }

    static CardPresentation? LiveCard(IPodCardModule module) =>
        module.Presentation is { Visibility: not CardVisibility.Hidden } card ? card : null;
}

// Title and Detail show on the stretched pill; OpenTitle replaces them once open.
// The body is rebuilt only when Key changes, so a press or drag survives unrelated updates.
public sealed record DrawerHome(string Title, string? Detail, string OpenTitle, string Key, Func<IEnumerable<FrameworkElement>> Build);
