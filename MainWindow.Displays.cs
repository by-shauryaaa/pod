using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using AgyPet.Config;
using AgyPet.Native;
using Microsoft.Win32;

namespace AgyPet;

// Settings → Pod & tray → Display: the pod lives on the chosen display (empty = the main one), and goes back
// to it whenever displays are plugged in, unplugged or rearranged. A display that's gone falls back to the main one.
public partial class MainWindow
{
    private void InitializeDisplays()
    {
        SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
        Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        if (SettingsService.Instance.Display.Length > 0)
            Dispatcher.BeginInvoke(() => MoveToDisplay(SettingsService.Instance.Display), DispatcherPriority.Loaded);
    }

    private void DisplaySettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => MoveToDisplay(SettingsService.Instance.Display), DispatcherPriority.Background);

    // Snaps the pod to its preset (top centre for a dragged position) on the display with this device name.
    public void MoveToDisplay(string device)
    {
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        if (target == null) return;
        var displays = Displays.All();
        var display = displays.FirstOrDefault(d => device.Length > 0 && d.Device == device) ?? displays.FirstOrDefault(d => d.Primary);
        if (display == null) return;
        var fromDevice = target.TransformFromDevice;
        var area = new Rect(fromDevice.Transform(display.WorkArea.TopLeft), fromDevice.Transform(display.WorkArea.BottomRight));
        string preset = SettingsService.Instance.PositionPreset is "Top left" or "Top right" ? SettingsService.Instance.PositionPreset : "Top centre";
        SnapToPreset(preset, area);
        if (SettingsService.Instance.PositionPreset != preset) SettingsService.Instance.PositionPreset = preset;
    }
}
