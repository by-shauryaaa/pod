using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

public static class ShellReveal
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr ILCreateFromPathW(string path);
    [DllImport("shell32.dll")]
    private static extern void ILFree(IntPtr pidl);
    [DllImport("shell32.dll")]
    private static extern IntPtr ILFindLastID(IntPtr pidl);
    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(IntPtr folder, uint count, IntPtr items, uint flags);
    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(IntPtr folder, uint count, IntPtr[] items, uint flags);

    public static void File(string path)
    {
        IntPtr pidl = ILCreateFromPathW(path);
        if (pidl == IntPtr.Zero) return;
        try { SHOpenFolderAndSelectItems(pidl, 0, IntPtr.Zero, 0); }
        finally { ILFree(pidl); }
    }

    // Opens one Explorer window on the folder with every file in it selected.
    public static void Files(string folder, IReadOnlyList<string> paths)
    {
        if (paths.Count == 1) { File(paths[0]); return; }
        IntPtr parent = ILCreateFromPathW(folder);
        if (parent == IntPtr.Zero) return;
        var items = new List<IntPtr>();
        try
        {
            foreach (string path in paths)
                if (ILCreateFromPathW(path) is var pidl && pidl != IntPtr.Zero) items.Add(pidl);
            if (items.Count == 0) { Folder(folder); return; }
            // Child items are the last ID of each absolute PIDL, relative to the parent folder.
            SHOpenFolderAndSelectItems(parent, (uint)items.Count, items.Select(ILFindLastID).ToArray(), 0);
        }
        finally
        {
            foreach (var pidl in items) ILFree(pidl);
            ILFree(parent);
        }
    }

    public static void Folder(string path)
    {
        if (Directory.Exists(path)) Process.Start(new ProcessStartInfo(Path.GetFullPath(path)) { UseShellExecute = true });
    }

    public static void OpenFile(string path)
    {
        if (System.IO.File.Exists(path))
        {
            try { Process.Start(new ProcessStartInfo(Path.GetFullPath(path)) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
        }
    }
}
