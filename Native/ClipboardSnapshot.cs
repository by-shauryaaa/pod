using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AgyPet.Native;

// Everything on the clipboard, copied byte for byte so it can be put back: text, formatting, images and copied files.
// The clipboard must already be open for Take and Put.
internal sealed class ClipboardSnapshot
{
    [DllImport("user32.dll")] private static extern uint EnumClipboardFormats(uint format);
    [DllImport("user32.dll")] private static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll")] private static extern nint SetClipboardData(uint format, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormatW(string name);
    [DllImport("kernel32.dll")] private static extern nint GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll")] private static extern nint GlobalFree(nint memory);
    [DllImport("kernel32.dll")] private static extern nint GlobalLock(nint memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint memory);
    [DllImport("kernel32.dll")] private static extern nuint GlobalSize(nint memory);
    [DllImport("user32.dll")] private static extern nint CopyImage(nint image, uint type, int width, int height, uint flags);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("gdi32.dll")] private static extern uint GetEnhMetaFileBits(nint file, uint size, byte[]? bits);
    [DllImport("gdi32.dll")] private static extern nint SetEnhMetaFileBits(uint size, byte[] bits);

    public const uint UnicodeText = 13;
    private const uint Bitmap = 2, MetafilePicture = 3, Dib = 8, Palette = 9, DibV5 = 17, EnhancedMetafile = 14, FileDrop = 15;
    private const uint MovableMemory = 2;
    private const long Largest = 128L << 20;

    // Windows leaves content carrying these out of clipboard history and cloud sync.
    private static readonly uint NoHistory = RegisterClipboardFormatW("CanIncludeInClipboardHistory"), NoCloud = RegisterClipboardFormatW("CanUploadToCloudClipboard");
    // Files that don't exist on disk, such as mail attachments: only the app they came from can hand them over.
    private static readonly uint VirtualFiles = RegisterClipboardFormatW("FileGroupDescriptorW");

    private readonly List<(uint Format, byte[] Data)> _items = new();

    private nint _bitmap; // Windows' own copy of a picture, owned until it's put back

    public bool IsEmpty => _items.Count == 0 && _bitmap == 0;

    ~ClipboardSnapshot() { if (_bitmap != 0) DeleteObject(_bitmap); }

    // Null when something would be lost by putting it back.
    public static ClipboardSnapshot? Take()
    {
        var snapshot = new ClipboardSnapshot();
        var formats = new List<uint>();
        for (uint f = EnumClipboardFormats(0); f != 0; f = EnumClipboardFormats(f)) formats.Add(f);
        if (formats.Contains(VirtualFiles) && !formats.Contains(FileDrop)) return null;
        long total = 0;
        // Windows lists what the app gave first, then what it can make from that. When the app gave a bitmap, the other
        // picture formats are made from it, and putting those back as well shifts the pixels.
        int bitmap = formats.IndexOf(Bitmap), dib = formats.FindIndex(f => f is Dib or DibV5);
        bool ownBitmap = bitmap >= 0 && (dib < 0 || bitmap < dib);
        foreach (uint format in formats)
        {
            if (format == Bitmap && ownBitmap)
            {
                nint picture = GetClipboardData(format);
                if (picture != 0 && (snapshot._bitmap = CopyImage(picture, 0, 0, 0, 0)) == 0) return null;
                continue;
            }
            if (format is Dib or DibV5 && ownBitmap) continue;
            // These hold handles, not bytes. Windows makes each of them again from a format that is saved.
            if (format is Bitmap or MetafilePicture or Palette) continue;
            if (format is >= 0x0080 and <= 0x008E or >= 0x0200 and <= 0x03FF) continue; // an app's private handles
            nint handle = GetClipboardData(format);
            if (handle == 0) continue; // promised, but its app no longer delivers
            if ((format == EnhancedMetafile ? CopyMetafile(handle) : CopyMemory(handle)) is not { } data) return null;
            if ((total += data.Length) > Largest) return null;
            snapshot._items.Add((format, data));
        }
        return formats.Count > 0 && snapshot.IsEmpty ? null : snapshot;
    }

    // Kept out of clipboard history: it is already there from when it was first copied.
    public void Put()
    {
        bool any = !IsEmpty;
        if (_bitmap != 0 && SetClipboardData(Bitmap, _bitmap) != 0) _bitmap = 0; // now Windows owns it
        foreach (var (format, data) in _items)
        {
            nint handle = format == EnhancedMetafile ? SetEnhMetaFileBits((uint)data.Length, data) : ToMemory(data);
            if (handle != 0 && SetClipboardData(format, handle) == 0 && format != EnhancedMetafile) GlobalFree(handle);
        }
        if (any) KeepOutOfHistory();
    }

    public static void KeepOutOfHistory()
    {
        foreach (uint format in new[] { NoHistory, NoCloud })
        {
            nint no = ToMemory(new byte[4]);
            if (no != 0 && SetClipboardData(format, no) == 0) GlobalFree(no);
        }
    }

    public static nint TextMemory(string text) => ToMemory(MemoryMarshal.AsBytes((text + "\0").AsSpan()));

    private static byte[]? CopyMemory(nint handle)
    {
        nuint size = GlobalSize(handle);
        if (size == 0 || size > (nuint)Largest) return size == 0 ? [] : null;
        nint memory = GlobalLock(handle);
        if (memory == 0) return null;
        var data = new byte[(int)size];
        Marshal.Copy(memory, data, 0, data.Length);
        GlobalUnlock(handle);
        return data;
    }

    private static byte[]? CopyMetafile(nint handle)
    {
        var data = new byte[GetEnhMetaFileBits(handle, 0, null)];
        return data.Length > 0 && GetEnhMetaFileBits(handle, (uint)data.Length, data) > 0 ? data : null;
    }

    private static unsafe nint ToMemory(ReadOnlySpan<byte> data)
    {
        nint handle = GlobalAlloc(MovableMemory, (nuint)Math.Max(1, data.Length));
        if (handle == 0) return 0;
        nint memory = GlobalLock(handle);
        if (memory == 0) { GlobalFree(handle); return 0; }
        data.CopyTo(new Span<byte>((void*)memory, data.Length));
        GlobalUnlock(handle);
        return handle;
    }
}
