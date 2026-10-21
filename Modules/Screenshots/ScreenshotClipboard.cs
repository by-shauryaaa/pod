using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace AgyPet.Modules.Screenshots;

public static class ScreenshotClipboard
{
    // One screenshot: a file (Explorer, chat uploads), the PNG bytes (keeps transparency) and a bitmap (Paint, Word).
    public static DataObject Image(string path, BitmapSource? full)
    {
        var data = Files(new[] { path });
        if (Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
        {
            try { data.SetData("PNG", new MemoryStream(File.ReadAllBytes(path)), false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        if (full != null) data.SetImage(full);
        return data;
    }

    // A clipboard holds one picture, so several screenshots go as files.
    public static DataObject Files(IEnumerable<string> paths)
    {
        var list = new StringCollection();
        foreach (string path in paths) list.Add(path);
        var data = new DataObject();
        data.SetFileDropList(list);
        return data;
    }

    public static DataObject Text(string text)
    {
        var data = new DataObject();
        data.SetText(text);
        return data;
    }

    // Another app can hold the clipboard briefly (CLIPBRD_E_CANT_OPEN). Returns false if it stayed busy.
    public static bool Set(IDataObject data)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try { Clipboard.SetDataObject(data, true); return true; }
            catch (Exception ex) when (ex is COMException or ExternalException) { Thread.Sleep(50); }
        }
        return false;
    }
}
