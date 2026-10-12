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

        // Check for CLI Subcommands
        if (args.Length > 0 && args[0].ToLowerInvariant() != "--demo")
        {
            AttachConsole(ATTACH_PARENT_PROCESS);

            string command = args[0].ToLowerInvariant();
            if (command == "hook")
            {
                int exitCode = await HookHandler.RunAsync(args);
                Environment.Exit(exitCode);
                return;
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

            if (command == "help" || command == "--help" || command == "-h")
            {
                Console.WriteLine("agPod - Desktop Companion for Google Antigravity");
                Console.WriteLine("Usage:");
                Console.WriteLine("  agPod.exe                  Launch the floating pod overlay");
                Console.WriteLine("  agPod.exe install          Register global Antigravity hooks");
                Console.WriteLine("  agPod.exe uninstall        Unregister global Antigravity hooks");
                Console.WriteLine("  agPod.exe hook <kind>      Execute hook handler (status|approve|done)");
                Environment.Exit(0);
                return;
            }
        }

        AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "agPod");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "crash.log"), ev.ExceptionObject?.ToString() ?? "Unknown exception");
            }
            catch { }
        };

        DispatcherUnhandledException += (s, ev) =>
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "agPod");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "dispatcher_crash.log"), ev.Exception.ToString());
            }
            catch { }
        };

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
