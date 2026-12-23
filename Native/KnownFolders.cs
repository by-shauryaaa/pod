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

    // A new PC has no Screenshots folder until the first capture. Windows makes its own here, icon and all.
    public static void CreateScreenshots() => Resolve(new Guid("B7BEDE81-DF94-4682-A7D8-57A52620B86F"), () => "", CreateFlag);
    private const uint CreateFlag = 0x8000; // KF_FLAG_CREATE

    private static string Resolve(Guid id, Func<string> fallback, uint flags = 0)
    {
        IntPtr path = IntPtr.Zero;
        try
        {
            if (SHGetKnownFolderPath(ref id, flags, IntPtr.Zero, out path) == 0
                && Marshal.PtrToStringUni(path) is { Length: > 0 } value) return value;
        }
        finally { if (path != IntPtr.Zero) Marshal.FreeCoTaskMem(path); }
        return fallback();
    }
}
