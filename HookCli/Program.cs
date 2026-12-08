using System;
using System.Threading.Tasks;
using AgyPet.Hook;

namespace AgyPet.HookCli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 1 && string.Equals(args[0], "--check", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }
        // Accept both "agPod-hook.exe <kind>" and "agPod-hook.exe hook <kind>".
        string[] hookArgs = args.Length > 0 && string.Equals(args[0], "hook", StringComparison.OrdinalIgnoreCase)
            ? args
            : ["hook", .. args];
        return await HookHandler.RunAsync(hookArgs);
    }
}
