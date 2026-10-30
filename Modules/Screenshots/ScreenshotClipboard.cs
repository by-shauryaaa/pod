using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace AgyPet.Modules.Screenshots;

public static class ScreenshotClipboard
{
    // Several screenshots or dragged screenshot as files.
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
