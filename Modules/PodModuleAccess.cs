using System.Windows;
using System.Windows.Media;
using AgyPet.Controls;

namespace AgyPet.Modules;

// Manual access is independent of a module's automatic notification presentation.
public interface IPodModuleAccess
{
    Geometry LauncherIcon { get; }
    Color LauncherColor { get; }
    MeshPalette? LauncherMesh => null;
    FrameworkElement CreateAccessView();
    void ApplyAccessContent(FrameworkElement view, bool expanded);
}

// A card module with no icon and nothing to open manually (the Scrobbler's flash) stays out of the drawer.
public interface IPodDrawerHidden { }
