using AgyPet.Modules;
using AgyPet.Modules.Calendar;
using AgyPet.Modules.CaptivePortal;
using AgyPet.Modules.Downloads;
using AgyPet.Modules.Music;
using AgyPet.Modules.Pomodoro;
using AgyPet.Modules.Screenshots;
using AgyPet.Modules.Scrobbler;

namespace AgyPet.Controls;

public static class DemoControl
{
    public static void StopAll()
    {
        (ModuleRegistry.Get(CalendarModule.ModuleId) as CalendarModule)?.StopDemo();
        (ModuleRegistry.Get(MusicModule.ModuleId) as MusicModule)?.StopDemo();
        (ModuleRegistry.Get(PomodoroModule.ModuleId) as PomodoroModule)?.StopDemo();
        (ModuleRegistry.Get(ScreenshotsModule.ModuleId) as ScreenshotsModule)?.StopDemo();
        (ModuleRegistry.Get(DownloadsModule.ModuleId) as DownloadsModule)?.StopDemo();
        (ModuleRegistry.Get(CaptivePortalModule.ModuleId) as CaptivePortalModule)?.StopDemo();
        (ModuleRegistry.Get(ScrobblerModule.ModuleId) as ScrobblerModule)?.StopDemo();
    }
}
