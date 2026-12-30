using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgyPet.Native;

static class PasteTests
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern nint GetShellWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint window, StringBuilder text, int size);
    delegate bool EnumProc(nint window, nint data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, nint data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool EmptyClipboard();

    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public int Size; public uint Time; }

    // The PC's owner took over. Their windows must never get the test's keys.
    sealed class Interrupted : Exception { }
    static nint _expected;
    static double IdleSeconds() { var i = new LastInput { Size = 8 }; GetLastInputInfo(ref i); return (uint)(Environment.TickCount - (int)i.Time) / 1000.0; }
    static bool IsOurs(nint window) => _expected == 0 || window == _expected;

    const int RestoredBy = 2300; // a little after pod puts the old clipboard back
    const string Words = "Hello from pod: “quotes”, naïve café, 50% & done.";

    static void Check(bool condition, string message) { if (!condition && !IsOurs(GetForegroundWindow())) throw new Interrupted(); if (!condition) throw new Exception("Pasting: " + message); }

    // The rules that need no windows.
    public static void Run()
    {
        Check(PasteTarget.KeysFor("WindowsTerminal") == PasteKeys.CtrlShiftV && PasteTarget.KeysFor("mintty") == PasteKeys.ShiftInsert && PasteTarget.KeysFor("notepad") == PasteKeys.CtrlV, "terminals get their own keys");
        Check(PasteTarget.IsNowhere(ControlType.Edit, true, true) && !PasteTarget.IsNowhere(ControlType.Edit, true, false) && !PasteTarget.IsNowhere(ControlType.Edit, false, false), "only a text box that says it's read-only is refused");
        Check(PasteTarget.IsNowhere(ControlType.Button, false, false) && PasteTarget.IsNowhere(ControlType.ListItem, false, false), "buttons and list items take no text");
        foreach (var type in new[] { ControlType.Document, ControlType.DataItem, ControlType.Custom, ControlType.Pane, ControlType.Text, ControlType.ComboBox, ControlType.Window })
            Check(!PasteTarget.IsNowhere(type, true, true) && !PasteTarget.IsNowhere(type, false, false), $"when unsure, paste ({type.ProgrammaticName})");
        Check(!PasteTarget.Describe(Environment.ProcessId).Elevated || Environment.IsPrivilegedProcess, "this test isn't an administrator");
        var system = Process.GetProcessesByName("winlogon").FirstOrDefault();
        Check(system == null || PasteTarget.Describe(system.Id).Elevated, "a process with more rights is recognised");
        Check(TextPaster.WithSpace("One.", false) == "One. " && TextPaster.WithSpace("One.", true) == "One." && TextPaster.WithSpace("One.\n", false) == "One.\n" && TextPaster.WithSpace("", false) == "", "one space after the text, except in a password");
        Console.WriteLine("Pasting: keys per app, where text can't go, and administrator checks passed.");
    }

    static void Pump(double ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    static bool Until(Func<bool> done, double ms) { var w = Stopwatch.StartNew(); while (!done() && w.ElapsedMilliseconds < ms) Pump(15); return done(); }
    static T Wait<T>(Task<T> task) { Check(Until(() => task.IsCompleted, 8000), "finishes in time"); return task.Result; }
    static string TitleOf(nint window) { var s = new StringBuilder(1024); GetWindowTextW(window, s, s.Capacity); return s.ToString(); }
    static nint Find(string title)
    {
        nint found = 0;
        EnumWindows((w, _) => { if (IsWindowVisible(w) && TitleOf(w).Contains(title)) { found = w; return false; } return true; }, 0);
        return found;
    }
    // Windows only lets the app that had the last key press bring a window forward, so press one that does nothing.
    static bool Front(nint window)
    {
        if (_expected == window && GetForegroundWindow() != window) throw new Interrupted(); // it was in front already
        _expected = 0;
        for (int i = 0; i < 5 && GetForegroundWindow() != window; i++) { KeySender.Tap(0xE8); SetForegroundWindow(window); Pump(80); }
        if (GetForegroundWindow() != window) return false;
        _expected = window;
        return true;
    }

    static ClipboardSnapshot? Snapshot()
    {
        for (int i = 0; i < 20; i++, Thread.Sleep(20)) if (OpenClipboard(0)) try { return ClipboardSnapshot.Take(); } finally { CloseClipboard(); }
        return null;
    }

    // Real clipboard, real keys, windows that come to the front for a few seconds each: --ui-paste [box] [chrome] [code] [terminal] [word]
    public static void Ui(string[] args)
    {
        if (!Until(() => IdleSeconds() > 60 && !FullscreenState.IsActive(), 540000)) { Console.WriteLine("Someone is using the PC, so the live paste tests didn't start."); return; }
        var mine = Snapshot() ?? throw new Exception("Pasting: what's on the clipboard now couldn't be put back, so this doesn't start");
        string folder = Path.Combine(Path.GetTempPath(), $"pod-paste-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        using var paster = new TextPaster();
        try
        {
            if (args.Contains("box")) Box(paster, folder);
            if (args.Contains("chrome")) App(() => Chrome(paster, folder));
            if (args.Contains("code")) App(() => Code(paster, folder));
            if (args.Contains("terminal")) App(() => Terminal(paster, folder));
            if (args.Contains("word")) App(() => Word(paster));
        }
        catch (Interrupted) { Console.WriteLine("Stopped: someone started using the PC."); return; }
        finally
        {
            Pump(RestoredBy);
            if (OpenClipboard(new WindowInteropHelper(new Window()).EnsureHandle())) try { EmptyClipboard(); mine.Put(); } finally { CloseClipboard(); }
            for (int i = 0; i < 20 && Directory.Exists(folder); i++) try { Directory.Delete(folder, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(150); }
        }
        Console.WriteLine("Live paste tests passed.");
    }

    // What was copied before must be back after pasting into a real app.
    static void App(Action test)
    {
        var old = new DataObject(DataFormats.UnicodeText, "old");
        old.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
        Clipboard.SetDataObject(old, true);
        test();
        _expected = 0;
        Check(Until(() => Clipboard.ContainsText() && Clipboard.GetText() == "old", 3500), "the old clipboard comes back");
    }

    static double Paste(TextPaster paster, nint window, PasteResult expected = PasteResult.Pasted)
    {
        Check(Front(window), $"\"{TitleOf(window)}\" comes to the front");
        var watch = Stopwatch.StartNew();
        var (result, _) = Wait(paster.PasteAsync(Words, TextPaster.LookAsync()));
        double ms = watch.Elapsed.TotalMilliseconds;
        Check(result == expected, $"expected {expected}, got {result} in \"{TitleOf(window)}\"");
        return ms;
    }

    static void Box(TextPaster paster, string folder)
    {
        var box = new TextBox { AcceptsReturn = true, FontSize = 16 };
        var window = new Window { Title = "pod paste test", Width = 300, Height = 110, Left = 0, Top = SystemParameters.WorkArea.Bottom - 110, Content = box };
        window.Show();
        nint handle = new WindowInteropHelper(window).Handle;
        void Clear() { Front(handle); box.Clear(); box.IsReadOnly = false; box.Focus(); }
        try
        {
            string file1 = Path.Combine(folder, "a.txt"), file2 = Path.Combine(folder, "b.txt");
            File.WriteAllText(file1, "a"); File.WriteAllText(file2, "b");
            var pixels = new byte[40 * 30 * 4];
            new Random(5).NextBytes(pixels);
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            var image = BitmapSource.Create(40, 30, 96, 96, PixelFormats.Bgr32, null, pixels, 160);
            static byte[] Bytes(BitmapSource s) { var c = new FormatConvertedBitmap(s, PixelFormats.Bgr24, null, 0); var b = new byte[120 * 30]; c.CopyPixels(b, 120, 0); return b; }

            var formatted = new DataObject();
            formatted.SetText("bold", TextDataFormat.UnicodeText); formatted.SetText(@"{\rtf1 {\b bold}}", TextDataFormat.Rtf); formatted.SetText("Version:0.9 <b>bold</b>", TextDataFormat.Html);
            var picture = new DataObject(); picture.SetImage(image);
            // The other common way to copy a picture: bottom row first, 3 bytes a pixel.
            var dib = new MemoryStream();
            using (var w = new BinaryWriter(dib, Encoding.UTF8, true))
            {
                w.Write(40); w.Write(40); w.Write(30); w.Write((short)1); w.Write((short)24); w.Write(0); w.Write(3600); w.Write(0L); w.Write(0L);
                byte[] rows = Bytes(image);
                for (int y = 29; y >= 0; y--) w.Write(rows, y * 120, 120);
            }
            var rawPicture = new DataObject(); rawPicture.SetData(DataFormats.Dib, dib);
            var files = new DataObject(); files.SetFileDropList([file1, file2]);
            files.SetData("Preferred DropEffect", new MemoryStream([2, 0, 0, 0])); // cut, not copy
            var cases = new (string Name, DataObject Data, Func<bool> Back)[]
            {
                ("text", new DataObject(DataFormats.UnicodeText, "old text"), () => Clipboard.GetText() == "old text"),
                ("formatted text", formatted, () => Clipboard.GetText() == "bold" && Clipboard.GetText(TextDataFormat.Rtf).Contains(@"\b bold") && Clipboard.GetText(TextDataFormat.Html).Contains("<b>")),
                ("an image", picture, () => Clipboard.GetImage() is { } back && Bytes(back).SequenceEqual(Bytes(image))),
                ("a DIB picture", rawPicture, () => Clipboard.GetImage() is { } back && Bytes(back).SequenceEqual(Bytes(image))),
                ("cut files", files, () => Clipboard.GetFileDropList().Cast<string>().SequenceEqual([file1, file2]) && Clipboard.GetData("Preferred DropEffect") is MemoryStream m && m.ReadByte() == 2),
            };
            var times = new List<double>();
            foreach (var (name, data, back) in cases)
            {
                Clipboard.SetDataObject(data, true);
                string before = Describe();
                Check(back(), $"{name} can be read back before pasting ({before})");
                Clear();
                times.Add(Paste(paster, handle));
                Check(Until(() => box.Text.Length > 0, 500) && box.Text == Words + " ", $"with {name} copied, exactly the words and a space arrive ({box.Text})");
                Pump(RestoredBy);
                Check(back(), $"{name} comes back (before: {before}; after: {Describe()})");
            }

            Clipboard.SetText("old"); Clear(); Paste(paster, handle); Pump(1500);
            Check(Clipboard.GetText() == Words + " ", "an app that reads it again late still gets the words"); Pump(RestoredBy - 1500);
            Check(Clipboard.GetText() == "old", "and then the old clipboard is back");

            Clipboard.Clear(); Clear(); Paste(paster, handle); Pump(RestoredBy);
            Check(box.Text == Words + " " && Clipboard.GetDataObject()?.GetFormats().Length is null or 0, "an empty clipboard ends up empty");

            Clipboard.SetText("old"); Clear(); Paste(paster, handle); Clipboard.SetText("new"); Pump(RestoredBy);
            Check(Clipboard.GetText() == "new", "something copied in between wins");

            Clipboard.SetText("old"); Clear();
            var first = paster.PasteAsync("One.", TextPaster.LookAsync()); var second = paster.PasteAsync("Two.", TextPaster.LookAsync());
            Wait(first); Wait(second); Pump(RestoredBy);
            Check(box.Text == "One. Two. " && Clipboard.GetText() == "old", $"two in a row keep their order and the first clipboard ({box.Text})");

            // A mail attachment can't be saved, so the words are typed.
            var mail = new DataObject(); mail.SetData("FileGroupDescriptorW", new MemoryStream(new byte[600])); mail.SetData("pod test", "kept");
            Clipboard.SetDataObject(mail, true); Clear(); Paste(paster, handle);
            Check(Until(() => box.Text == Words + " ", 1000) && Clipboard.GetData("pod test") as string == "kept", $"typed instead, and the clipboard is untouched ({box.Text})");

            Clipboard.SetText("old"); Clear(); box.IsReadOnly = true; Paste(paster, handle, PasteResult.Nowhere);
            Check(Clipboard.GetText() == "old", "a read-only box is refused before the clipboard is touched");

            var password = new PasswordBox(); window.Content = password; Pump(100); password.Focus(); Pump(50); Front(handle);
            var (pasted, secret) = Wait(paster.PasteAsync(Words, TextPaster.LookAsync())); Pump(RestoredBy);
            Check(pasted == PasteResult.Pasted && secret && password.Password == Words, "a password box takes the text without a space and is recognised");

            // Nothing in this window wants text, but it doesn't say so.
            window.Content = new Border { Focusable = true }; Pump(100); ((Border)window.Content).Focus(); Pump(50);
            double gaveUp = Paste(paster, handle, PasteResult.Nowhere); Pump(100);
            Check(Clipboard.GetText() == "old", "nobody took the text: that's noticed, and the clipboard is back");

            Check(Wait(paster.CopyAsync("for later")) && Clipboard.GetText() == "for later", "Copy leaves the text on the clipboard");

            _expected = 0;
            window.Hide();
            if (Front(GetShellWindow())) { Wait(paster.CopyAsync("old")); Check(Wait(paster.PasteAsync(Words, TextPaster.LookAsync())).Result == PasteResult.Nowhere, "the desktop is nowhere"); Console.WriteLine("Desktop: Not pasted"); }
            Console.WriteLine($"Text box: words arrive in {string.Join(", ", times.Select(t => t.ToString("F0")))} ms; text, formatting, an image and cut files all come back. Notices a failed paste after {gaveUp:F0} ms");
        }
        finally { window.Close(); }
    }

    static string Describe()
    {
        var picture = Clipboard.GetImage();
        return string.Join(", ", Clipboard.GetDataObject()!.GetFormats(false)) + (picture == null ? "" : $", {picture.PixelWidth}x{picture.PixelHeight} {picture.Format}");
    }

    static void Chrome(TextPaster paster, string folder)
    {
        _expected = 0;
        string page = Path.Combine(folder, "page.html"), profile = Path.Combine(folder, "chrome");
        File.WriteAllText(page, "<meta charset=utf-8><title>pod-chrome-empty</title><textarea autofocus style='width:90%;height:60%' oninput=\"document.title='pod-chrome:'+this.value\"></textarea>");
        using var chrome = Process.Start(new ProcessStartInfo(@"C:\Program Files\Google\Chrome\Application\chrome.exe",
            $"--user-data-dir=\"{profile}\" --no-first-run --no-default-browser-check --disable-sync --window-size=400,200 --window-position=0,600 \"--app={new Uri(page)}\""))!;
        try
        {
            Check(Until(() => Find("pod-chrome-empty") != 0, 15000), "Chrome opens"); Pump(500);
            nint window = Find("pod-chrome-empty");
            double ms = Paste(paster, window);
            Check(Until(() => TitleOf(window).Contains(Words), 2000), $"Chrome got the words ({TitleOf(window)})");
            Console.WriteLine($"Chrome: {ms:F0} ms");
        }
        finally { chrome.Kill(true); chrome.WaitForExit(3000); }
    }

    static void Code(TextPaster paster, string folder)
    {
        _expected = 0;
        string data = Path.Combine(folder, "code"), file = Path.Combine(folder, "pod-code-test.txt");
        Directory.CreateDirectory(Path.Combine(data, "User"));
        File.WriteAllText(Path.Combine(data, "User", "settings.json"), """{"files.autoSave":"afterDelay","files.autoSaveDelay":200,"security.workspace.trust.enabled":false,"workbench.startupEditor":"none","telemetry.telemetryLevel":"off","update.mode":"none","chat.disableAIFeatures":true}""");
        File.WriteAllText(file, "");
        using var code = Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe"),
            $"--user-data-dir \"{data}\" --extensions-dir \"{Path.Combine(folder, "ext")}\" --disable-extensions --skip-welcome --skip-release-notes -n \"{file}\"") { RedirectStandardOutput = true, RedirectStandardError = true })!;
        try
        {
            Check(Until(() => Find("pod-code-test") != 0, 25000), "VS Code opens"); Pump(3000);
            double ms = Paste(paster, Find("pod-code-test"));
            string Read() { using var s = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); return s.ReadToEnd(); }
            Check(Until(() => Read() == Words + " ", 3000), $"VS Code got the words ({Read()})");
            Console.WriteLine($"VS Code: {ms:F0} ms");
        }
        finally { code.Kill(true); code.WaitForExit(3000); }
    }

    static void Terminal(TextPaster paster, string folder)
    {
        _expected = 0;
        string result = Path.Combine(folder, "typed.txt"), script = Path.Combine(folder, "ask.ps1");
        File.WriteAllText(script, $"[Console]::InputEncoding=[Text.Encoding]::UTF8; $x = Read-Host 'Paste'; [IO.File]::WriteAllText('{result}', $x)");
        Process.Start(new ProcessStartInfo("wt.exe", $"-w new --title pod-terminal-test --suppressApplicationTitle powershell -NoProfile -ExecutionPolicy Bypass -File \"{script}\"") { UseShellExecute = true });
        Check(Until(() => Find("pod-terminal-test") != 0, 10000), "Windows Terminal opens"); Pump(2500);
        nint window = Find("pod-terminal-test");
        double ms = Paste(paster, window); Pump(300);
        Check(GetForegroundWindow() == window, "still in front"); KeySender.Tap(0x0D);
        Check(Until(() => File.Exists(result), 4000), "Windows Terminal answers"); Pump(200);
        Check(File.ReadAllText(result) == Words + " ", $"Windows Terminal got the words ({File.ReadAllText(result)})");
        Console.WriteLine($"Windows Terminal: {ms:F0} ms");
    }

    static void Word(TextPaster paster)
    {
        _expected = 0;
        if (Process.GetProcessesByName("WINWORD").Length > 0) { Console.WriteLine("Word is already open, so it was left alone and not tested."); return; }
        dynamic word = Activator.CreateInstance(Type.GetTypeFromProgID("Word.Application")!)!;
        try
        {
            word.Visible = true;
            dynamic document = word.Documents.Add();
            document.ActiveWindow.Caption = "pod-word-test";
            Check(Until(() => Find("pod-word-test") != 0, 15000), "Word opens"); Pump(1500);
            double ms = Paste(paster, Find("pod-word-test")); Pump(RestoredBy);
            Paste(paster, Find("pod-word-test")); Pump(RestoredBy);
            string text = ((string)document.Content.Text).TrimEnd('\r');
            // Word drops a space at the end of a paragraph, and adds it when more follows.
            Check(text.TrimEnd() == Words + " " + Words, $"Word got the words ({text})");
            Console.WriteLine($"Word: {ms:F0} ms");
        }
        finally { word.Quit(0); }
    }
}
