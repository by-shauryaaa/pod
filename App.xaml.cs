using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using AgyPet.Hook;
using AgyPet.Install;
using AgyPet.Ipc;
using AgyPet.Models;

namespace AgyPet;

public partial class App : Application
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    private const int ATTACH_PARENT_PROCESS = -1;
    private static Mutex? _singleInstanceMutex;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var args = e.Args;

        // Check for CLI Subcommands. A toast launches the app with -ToastActivated: that's a GUI start.
        bool toastLaunch = args.Length > 0 && args[0].StartsWith("-ToastActivated", StringComparison.OrdinalIgnoreCase);
        // Settings → Privacy & data → Erase everything restarts agPod: wait for the old copy to exit first.
        bool restart = args.Length > 1 && args[0] == "--restart-after";
        if (restart && int.TryParse(args[1], out int oldPid))
        {
            try { using var old = System.Diagnostics.Process.GetProcessById(oldPid); old.WaitForExit(10000); }
            catch (ArgumentException) { }
        }
        if (args.Length > 0 && args[0].ToLowerInvariant() != "--demo" && !toastLaunch && !restart)
        {
            string command = args[0].ToLowerInvariant();
            if (command == "hook")
            {
                // Never call AttachConsole for hooks: on WinExe it replaces redirected stdin/stdout pipes.
                int exitCode = await HookHandler.RunAsync(args);
                Environment.Exit(exitCode);
                return;
            }

            if (!Console.IsInputRedirected && !Console.IsOutputRedirected)
            {
                AttachConsole(ATTACH_PARENT_PROCESS);
            }

            if (command == "install")
            {
                var (ok, msg) = HookInstaller.Install();
                Console.WriteLine(msg);
                Environment.Exit(ok ? 0 : 1);
                return;
            }

            if (command == "uninstall")
            {
                var (ok, msg) = HookInstaller.Uninstall();
                Console.WriteLine(msg);
                Environment.Exit(ok ? 0 : 1);
                return;
            }

            if (command == "purge-calendar-data")
            {
                // Uninstall cleanup: revoke Google access, delete stored credentials and the event cache.
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try
                {
                    await AgyPet.Modules.Calendar.CalendarSyncService.PurgeAllAsync(
                        AgyPet.Security.CredentialManagerStore.Instance, AgyPet.Modules.Calendar.CalendarServices.SharedHttp, cts.Token);
                }
                catch (Exception) { }
                new AgyPet.Modules.Calendar.CalendarCache(AgyPet.Modules.Calendar.CalendarCache.DefaultDirectory).Delete();
                try
                {
                    string dir = AgyPet.Modules.Calendar.CalendarCache.DefaultDirectory;
                    if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                }
                catch (Exception) { }
                Console.WriteLine("Calendar data removed.");
                Environment.Exit(0);
                return;
            }

            if (command == "purge-scrobbler-data")
            {
                // Uninstall cleanup: delete the Last.fm key, secret and session. Last.fm has no revoke call for desktop sessions.
                try { AgyPet.Modules.Scrobbler.LastFm.LastFmCredentials.DeleteAll(AgyPet.Security.CredentialManagerStore.Instance); }
                catch (Exception) { }
                Console.WriteLine("Last.fm credentials removed. To revoke access completely, use last.fm → Settings → Applications.");
                Environment.Exit(0);
                return;
            }

            if (command == "purge-all-data")
            {
                // Uninstall cleanup: remove stored credentials, settings, caches, logs and Windows startup entry.
                try { await AgyPet.Utils.AppDataStore.PurgeForUninstallAsync(); }
                catch (Exception) { }
                Console.WriteLine("All agPod data removed.");
                Environment.Exit(0);
                return;
            }

            if (command == "help" || command == "--help" || command == "-h")
            {
                Console.WriteLine("agPod - Desktop Companion for Google Antigravity");
                Console.WriteLine("Usage:");
                Console.WriteLine("  agPod.exe                  Launch the floating pod overlay");
                Console.WriteLine("  agPod.exe install          Register global Antigravity hooks");
                Console.WriteLine("  agPod.exe uninstall        Unregister global Antigravity hooks");
                Console.WriteLine("  agPod.exe hook <kind>      Execute hook handler (status|approve|done)");
                Console.WriteLine("  agPod.exe purge-calendar-data  Remove Google Calendar sign-ins and cached events");
                Console.WriteLine("  agPod.exe purge-scrobbler-data Remove the stored Last.fm key, secret and session");
                Console.WriteLine("  agPod.exe purge-all-data       Remove all stored credentials, settings, caches and logs");
                Environment.Exit(0);
                return;
            }
        }

        AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
            AgyPet.Utils.CrashLog.Write("AppDomain.UnhandledException", ev.ExceptionObject as Exception, ev.ExceptionObject?.ToString());

        DispatcherUnhandledException += (s, ev) =>
            AgyPet.Utils.CrashLog.Write("DispatcherUnhandledException", ev.Exception);

        // GUI Mode: Ensure single instance
        const string mutexName = @"Local\agPod_SingleInstance_Mutex";
        try
        {
            _singleInstanceMutex = new Mutex(true, mutexName, out bool createdNew);
            _ownsMutex = createdNew;
            if (!createdNew)
            {
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
                try
                {
                    NamedPipeClient.SendFireAndForgetAsync(new IpcMessage { Type = "open-settings" }, 300).GetAwaiter().GetResult();
                }
                catch { }
                Environment.Exit(0);
                return;
            }
        }
        catch
        {
            // Mutex error fallback
        }

        bool isDemo = args.Length > 0 && args[0].ToLowerInvariant() == "--demo";

        // Register toast activation early so a toast that launched the app is handled.
        AgyPet.Notifications.ToastNotificationService.Initialize();
        HookInstaller.MigrateHooksIfNeeded();

        var mainWindow = new MainWindow();
        mainWindow.Show();

        if (isDemo)
        {
            mainWindow.StartDemoCycle();
        }
    }

    private static bool _ownsMutex = false;

    protected override void OnExit(ExitEventArgs e)
    {
        if (_ownsMutex && _singleInstanceMutex != null)
        {
            try
            {
                _singleInstanceMutex.ReleaseMutex();
            }
            catch { }
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }
        base.OnExit(e);
    }
}
