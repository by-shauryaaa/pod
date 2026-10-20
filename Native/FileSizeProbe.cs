using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AgyPet.Native;

public static class FileSizeProbe
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileSizeEx(SafeFileHandle handle, out long size);

    public static long? Read(string path)
    {
        try
        {
            string full = Path.GetFullPath(path);
            if (full.Length >= 260 && !full.StartsWith(@"\\?\", StringComparison.Ordinal))
                full = full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..] : @"\\?\" + full;
            // Attribute access and complete sharing; never retain a handle across samples.
            using var handle = CreateFileW(full, 0x80, 0x1 | 0x2 | 0x4, IntPtr.Zero, 3, 0, IntPtr.Zero);
            return !handle.IsInvalid && GetFileSizeEx(handle, out long size) ? size : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
}
