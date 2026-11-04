using AgyPet.Modules;

namespace AgyPet.State;

public enum PodLauncherCorner { None, Left, Right }

// No presentation overrides, lifecycle calls or writes to module settings live here.
public sealed class PodLauncherController
{
    public IReadOnlyList<IPodCardModule> EnabledModules { get; private set; } = Array.Empty<IPodCardModule>();
    public bool IsOpen { get; private set; }
    public string? SelectedModuleId { get; private set; }
    public PodLauncherCorner Corner { get; private set; }
    public IPodCardModule? SelectedModule => EnabledModules.FirstOrDefault(m => m.Id == SelectedModuleId);

    public void Refresh(IEnumerable<IModule> modules)
    {
        EnabledModules = modules.OfType<IPodCardModule>().Where(m => m.IsEnabled && m is not IPodDrawerHidden).ToArray();
        if (SelectedModule == null) SelectedModuleId = null;
        if (EnabledModules.Count == 0) Close();
    }

    public void Reveal(PodLauncherCorner corner) => Corner = corner;
    public void Open()
    {
        IsOpen = EnabledModules.Count > 0;
        SelectedModuleId = null;
    }
    public bool Select(string id)
    {
        if (!IsOpen || !EnabledModules.Any(m => m.Id == id)) return false;
        SelectedModuleId = id;
        return true;
    }
    public void Back() => SelectedModuleId = null;
    public void Close()
    {
        IsOpen = false;
        SelectedModuleId = null;
        Corner = PodLauncherCorner.None;
    }
}
