using System.Runtime.CompilerServices;
using AgyPet.Boost;

namespace AgyPet;

// Volume boost's helper runs for as long as music plays, so it starts before any of WPF is loaded. Everything else is App.OnStartup's.
internal static class EntryPoint
{
    [STAThread]
    private static int Main(string[] args)
    {
        switch (args.FirstOrDefault())
        {
            case "boost": return BoostHelper.Run(args);
            case "restore-volumes": return RestoreVolumes(args.ElementAtOrDefault(1));
            default: RunApp(); return Environment.ExitCode;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)] private static void RunApp() => App.Main();
    [MethodImpl(MethodImplOptions.NoInlining)] private static int RestoreVolumes(string? namesFile) => BoostHelper.RestoreVolumes(Utils.AppDataStore.LocalDir, namesFile);
}
