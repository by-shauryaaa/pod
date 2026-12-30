using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace AgyPet.Native;

// Says when a registry key, or anything under it, changes. It costs nothing while nothing changes: no polling, and no
// thread of its own. The callback runs on a thread-pool thread, once when it starts and then after each change.
internal sealed class RegistryWatch : IDisposable
{
    [DllImport("advapi32.dll")]
    private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, uint filter, SafeWaitHandle signal, bool async);

    private const uint Names = 1, Values = 4, ThreadAgnostic = 0x10000000;

    private readonly RegistryKey _key;
    private readonly Action _changed;
    private readonly AutoResetEvent _signal = new(false);
    private readonly object _gate = new();
    private RegisteredWaitHandle? _wait;
    private bool _over;

    private RegistryWatch(RegistryKey key, Action changed) => (_key, _changed) = (key, changed);

    // Null when there's no such key or it can't be watched.
    public static RegistryWatch? Start(RegistryKey hive, string path, Action changed)
    {
        RegistryKey? key;
        try { key = hive.OpenSubKey(path, RegistryKeyPermissionCheck.ReadSubTree, RegistryRights.ReadKey); }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return null; }
        if (key == null) return null;
        var watch = new RegistryWatch(key, changed);
        if (!watch.Arm()) { watch.Dispose(); return null; }
        watch._wait = ThreadPool.RegisterWaitForSingleObject(watch._signal, (_, _) => watch.Notice(), null, Timeout.Infinite, executeOnlyOnce: false);
        ThreadPool.QueueUserWorkItem(_ => watch.Tell());
        return watch;
    }

    private bool Arm() => RegNotifyChangeKeyValue(_key.Handle, true, Names | Values | ThreadAgnostic, _signal.SafeWaitHandle, true) == 0;

    private void Notice()
    {
        lock (_gate)
        {
            if (_over) return;
            Arm(); // before anyone reads, or a change in between is lost
        }
        Tell();
    }

    private void Tell()
    {
        if (_over) return;
        try { _changed(); }
        catch (Exception ex) { Utils.CrashLog.Write("RegistryWatch", ex); }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_over) return;
            _over = true;
            _wait?.Unregister(null);
            _key.Dispose();
            _signal.Dispose();
        }
    }
}
