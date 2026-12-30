using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace VolumeBoostTest;

// Sets up Equalizer APO the way its own installer does, without its windows. Everything here needs admin rights except Switch.
// The steps are those of Setup.nsi and DeviceAPOInfo::install in Equalizer APO 1.4.2.
internal static class HiddenSetup
{
    private const string AudioKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Audio", Protected = "DisableProtectedAudioDG";
    private const string ApoKey = @"SOFTWARE\EqualizerAPO", SwitchKey = @"SOFTWARE\pod boost test", SwitchValue = "On";
    private const string OfficialKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\EqualizerAPO";
    private const string PreMix = "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}", PostMix = "{EC1CC9CE-FAED-4822-828A-82A81A6F018F}";
    private const string Effects = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},", Modes = "{d3993a3f-99c2-4402-b5ec-a92a0367664b},", EffectsOff = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";
    private const string DefaultMode = "{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}", NoValue = "!VALUE";
    private static readonly int[] EffectSlots = { 1, 2, 5, 6, 7 };

    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "pod boost test");
    private static readonly string BackupPath = Path.Combine(Folder, "original-device.json");
    private static readonly string LogPath = Path.Combine(AppContext.BaseDirectory, "setup-log.txt");
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    private static void Log(string text) => File.AppendAllText(LogPath, $"{Clock.Elapsed.TotalSeconds,5:F1} s  {text}{Environment.NewLine}");

    private static RegistryKey Device(string guid, bool write) =>
        Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\{guid}\FxProperties",
            write ? RegistryKeyPermissionCheck.ReadWriteSubTree : RegistryKeyPermissionCheck.Default, write ? RegistryRights.SetValue | RegistryRights.QueryValues : RegistryRights.QueryValues) ?? throw new InvalidOperationException("That output has no effects key");

    private static int Run(string file, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(file, arguments) { CreateNoWindow = true, UseShellExecute = false })!;
        if (!process.WaitForExit(45000)) throw new InvalidOperationException(Path.GetFileName(file) + " didn't finish");
        return process.ExitCode;
    }

    private static string System32(string name) => Path.Combine(Environment.SystemDirectory, name);

    private static void RestartAudio()
    {
        int code = Run(System32(@"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile", "-NonInteractive", "-Command", "Restart-Service AudioSrv -Force -ErrorAction Stop");
        if (code != 0) throw new InvalidOperationException("Windows audio didn't restart");
        Log("Windows audio restarted");
    }

    public static int Guarded(Action work)
    {
        File.Delete(LogPath);
        try { work(); Log("DONE"); return 0; }
        catch (Exception ex) { Log("FAILED: " + ex.Message); return 1; }
    }

    // Removes the normally installed Equalizer APO with its own uninstaller.
    public static void RemoveOfficial()
    {
        using var entry = Registry.LocalMachine.OpenSubKey(OfficialKey) ?? throw new InvalidOperationException("It isn't installed");
        string uninstaller = ((string)entry.GetValue("UninstallString")!).Trim('"');
        Run(uninstaller, "/S"); // It copies itself elsewhere and returns at once.
        var wait = Stopwatch.StartNew();
        while (Registry.LocalMachine.OpenSubKey(OfficialKey) is { } still) { still.Dispose(); if (wait.Elapsed.TotalSeconds > 40) throw new InvalidOperationException("The uninstaller didn't finish"); Thread.Sleep(250); }
        Log("Uninstalled");
        RestartAudio();
    }

    public static void Install(string files, string guid, string userSid)
    {
        using (var official = Registry.LocalMachine.OpenSubKey(OfficialKey)) if (official != null) throw new InvalidOperationException("Equalizer APO is already installed");
        try
        {
            Directory.CreateDirectory(Path.Combine(Folder, "config"));
            foreach (string file in Directory.GetFiles(files, "*.dll")) File.Copy(file, Path.Combine(Folder, Path.GetFileName(file)), true);
            // Only admins can change this file, since it could load plugins into Windows audio. The user can only flip the switch.
            File.WriteAllText(Path.Combine(Folder, "config", "config.txt"),
                $"Preamp: `(readRegDWORD(\"HKEY_LOCAL_MACHINE\\\\SOFTWARE\\\\pod boost test\", \"{SwitchValue}\") == 1) ? 6 : 0` dB\r\n");
            Log("Files copied");

            using (var key = Registry.LocalMachine.CreateSubKey(SwitchKey))
            {
                key.SetValue(SwitchValue, 0, RegistryValueKind.DWord);
                var security = key.GetAccessControl();
                security.AddAccessRule(new RegistryAccessRule(new SecurityIdentifier(userSid), RegistryRights.SetValue, AccessControlType.Allow));
                key.SetAccessControl(security);
            }
            using (var key = Registry.LocalMachine.CreateSubKey(ApoKey))
            {
                key.SetValue("InstallPath", Folder); key.SetValue("ConfigPath", Path.Combine(Folder, "config")); key.SetValue("EnableTrace", "false");
            }
            using (var key = Registry.LocalMachine.OpenSubKey(AudioKey, true)!) key.SetValue(Protected, 1, RegistryValueKind.DWord);
            int code = Run(System32("regsvr32.exe"), "/s", Path.Combine(Folder, "EqualizerAPO.dll"));
            if (code != 0) throw new InvalidOperationException($"regsvr32 returned {code}");
            Log("Registered with Windows");

            using (var device = Device(guid, true))
            using (var child = Registry.LocalMachine.CreateSubKey($@"{ApoKey}\Child APOs\{guid}"))
            {
                var original = EffectSlots.ToDictionary(slot => slot, slot => device.GetValue(Effects + slot) as string);
                File.WriteAllText(BackupPath, JsonSerializer.Serialize(original));
                foreach (var (slot, value) in original) child.SetValue(Effects + slot, value ?? NoValue);
                child.SetValue("PreMixChild", original[5] ?? original[1] ?? "");
                child.SetValue("PostMixChild", original[6] ?? original[2] ?? "");
                child.SetValue("AllowSilentBufferModification", "false");
                child.SetValue("Version", "2");
                foreach (int slot in new[] { 1, 2 }) device.DeleteValue(Effects + slot, false);
                device.SetValue(Effects + 5, PreMix); device.SetValue(Effects + 6, PostMix);
                foreach (int slot in new[] { 5, 6 }) if (device.GetValue(Modes + slot) == null) device.SetValue(Modes + slot, new[] { DefaultMode }, RegistryValueKind.MultiString);
                device.DeleteValue(EffectsOff, false);
            }
            Log("Headphones set up");
            RestartAudio();
        }
        catch { Remove(guid); throw; }
    }

    // Puts everything back as it was.
    public static void Remove(string guid)
    {
        if (File.Exists(BackupPath))
        {
            var original = JsonSerializer.Deserialize<Dictionary<int, string?>>(File.ReadAllText(BackupPath))!;
            using var device = Device(guid, true);
            foreach (var (slot, value) in original) if (value == null) device.DeleteValue(Effects + slot, false); else device.SetValue(Effects + slot, value);
            Log("Headphones put back");
        }
        string library = Path.Combine(Folder, "EqualizerAPO.dll");
        if (File.Exists(library)) Run(System32("regsvr32.exe"), "/u", "/s", library);
        Registry.LocalMachine.DeleteSubKeyTree(ApoKey, false);
        Registry.LocalMachine.DeleteSubKeyTree(SwitchKey, false);
        using (var key = Registry.LocalMachine.OpenSubKey(AudioKey, true)!) key.DeleteValue(Protected, false);
        RestartAudio();
        Thread.Sleep(1000);
        if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
        Log("Removed");
    }

    // Needs no admin rights.
    public static void Switch(bool on)
    {
        using var key = Registry.LocalMachine.OpenSubKey(SwitchKey, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.SetValue) ?? throw new InvalidOperationException("Not set up");
        key.SetValue(SwitchValue, on ? 1 : 0, RegistryValueKind.DWord);
    }
}
