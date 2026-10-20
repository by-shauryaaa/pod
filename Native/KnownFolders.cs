using System.IO;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

public static class KnownFolders
{
    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);

    public static string Downloads
    {
        get
        {
            var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr path = IntPtr.Zero;
            try
            {
                if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out path) == 0
                    && Marshal.PtrToStringUni(path) is { Length: > 0 } value) return value;
            }
            finally { if (path != IntPtr.Zero) Marshal.FreeCoTaskMem(path); }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }
}
