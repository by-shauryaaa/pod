using System.IO;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

public static class KnownFolders
{
    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);

    public static string Downloads => Resolve(new Guid("374DE290-123F-4565-9164-39C4925E467B"),
        () => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));

    // Where Win+PrtScn and Snipping Tool save by default; it follows the Location tab and OneDrive redirection.
    public static string Screenshots => Resolve(new Guid("B7BEDE81-DF94-4682-A7D8-57A52620B86F"),
        () => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots"));

    private static string Resolve(Guid id, Func<string> fallback)
    {
        IntPtr path = IntPtr.Zero;
        try
        {
            if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out path) == 0
                && Marshal.PtrToStringUni(path) is { Length: > 0 } value) return value;
        }
        finally { if (path != IntPtr.Zero) Marshal.FreeCoTaskMem(path); }
        return fallback();
    }
}
