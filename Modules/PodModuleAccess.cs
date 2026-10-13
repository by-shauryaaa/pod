using System.Windows;
using System.Windows.Media;

namespace AgyPet.Modules;

// Manual access is independent of a module's automatic notification presentation.
public interface IPodModuleAccess
{
    Geometry LauncherIcon { get; }
    Color LauncherColor { get; }
    FrameworkElement CreateAccessView();
    void ApplyAccessContent(FrameworkElement view, bool expanded);
}
