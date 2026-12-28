using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using AgyPet.Config;
using AgyPet.Modules;
using AgyPet.State;

static partial class Program
{
    // What the System mod costs in the real pod window: docs/system-module-plan.md §1 "Budget".
    // dotnet run --project Tests -- --system-cost
    static void RunSystemCostProbe(string[] args)
    {
        var app = CreateTestApp();
        ((AgyPet.Modules.Calendar.CalendarModule)ModuleRegistry.Get("calendar")!).UseServices(
            new AgyPet.Modules.Calendar.CalendarServices { Secrets = new AgyPet.Security.MemorySecretStore(), UseSystemEvents = false });
        SettingsService.Instance.EnableAntigravity = true;
        PetStateManager.Instance.ResetToReady();
        var window = CreateQuietPod();
        var process = Process.GetCurrentProcess();

        void Measure(string phase)
        {
            for (int i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            process.Refresh();
            Console.WriteLine($"{phase,-34} private {process.PrivateMemorySize64 / 1048576.0,6:0.0} MB  managed {GC.GetTotalMemory(true) / 1048576.0,5:0.00} MB  handles {process.HandleCount,4}  threads {process.Threads.Count,3}  window {window.Width:0} x {window.Height:0}");
        }

        window.Loaded += async (_, _) =>
        {
            try
            {
                await Task.Delay(6000);
                Measure("at rest");
            }
            catch (Exception ex) { Console.WriteLine(ex); }
            finally { window.Close(); }
        };
        app.Run(window);
    }
}
