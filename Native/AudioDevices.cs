using System;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

// Creates Windows' list of audio devices. Windows hands every caller the same object, and .NET refuses to cast it when two
// places each declare their own class for it, so it's created here without one. Callers cast it to their own interface.
internal static class AudioDevices
{
    private static readonly Guid EnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly Guid Unknown = new("00000000-0000-0000-C000-000000000046");

    [DllImport("ole32.dll", PreserveSig = false)]
    private static extern void CoCreateInstance(in Guid type, nint outer, int context, in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object created);

    public static object CreateEnumerator()
    {
        CoCreateInstance(EnumeratorClass, 0, 23, Unknown, out object created);
        return created;
    }
}
