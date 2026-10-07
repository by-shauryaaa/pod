using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using AgyPet.Hook;
using AgyPet.Install;

namespace AgyPet;

public partial class App : Application
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_HIDE = 0;
    private static Mutex? _singleInstanceMutex;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var args = e.Args;

        // Check for CLI Subcommands
        if (args.Length > 0)
        {
            string command = args[0].ToLowerInvariant();
            if (command == "hook")
            {
                int exitCode = await HookHandler.RunAsync(args);
                Shutdown(exitCode);
                return;
            }

            if (command == "install")
            {
                var (ok, msg) = HookInstaller.Install();
                Console.WriteLine(msg);
                Shutdown(ok ? 0 : 1);
                return;
            }

            if (command == "uninstall")
            {
                var (ok, msg) = HookInstaller.Uninstall();
                Console.WriteLine(msg);
                Shutdown(ok ? 0 : 1);
                return;
            }

            if (command == "help" || command == "--help" || command == "-h")
            {
                Console.WriteLine("Antigravity Pet - Desktop Companion for Google Antigravity");
                Console.WriteLine("Usage:");
                Console.WriteLine("  AgyPet.exe                  Launch the floating pet overlay");
                Console.WriteLine("  AgyPet.exe install          Register global Antigravity hooks");
                Console.WriteLine("  AgyPet.exe uninstall        Unregister global Antigravity hooks");
                Console.WriteLine("  AgyPet.exe hook <kind>      Execute hook handler (status|approve|done)");
                Shutdown(0);
                return;
            }
        }

        // GUI Mode: Hide the console window so only the floating pet overlay appears
        IntPtr consoleHwnd = GetConsoleWindow();
        if (consoleHwnd != IntPtr.Zero)
        {
            ShowWindow(consoleHwnd, SW_HIDE);
        }

        // GUI Mode: Ensure single instance
        const string mutexName = @"Local\AgyPet_SingleInstance_Mutex";
        _singleInstanceMutex = new Mutex(true, mutexName, out bool createdNew);
        if (!createdNew)
        {
            // Another instance of AgyPet is already running
            Shutdown(0);
            return;
        }

        var mainWindow = new MainWindow();
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
