using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;

namespace AgyPet.Native;

public enum PasteResult { Pasted, Nowhere }

// Puts text where the user is typing, through the clipboard, and then puts back whatever was on it.
// The text is only promised to the clipboard: Windows asks for it when an app really pastes, so pod knows whether one did.
public sealed class TextPaster : IDisposable
{
    [DllImport("user32.dll")] private static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll")] private static extern bool EmptyClipboard();
    [DllImport("user32.dll")] private static extern nint SetClipboardData(uint format, nint data);
    [DllImport("user32.dll")] private static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetOpenClipboardWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int processId);

    private const int RenderFormat = 0x0305, RenderAllFormats = 0x0306;
    private const nint MessageOnly = -3;
    // An app that is busy may take a moment to get to the keys. After this, nothing wanted the text.
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromMilliseconds(1500);
    // An app may look at the clipboard more than once for one paste.
    private static readonly TimeSpan RestoreAfter = TimeSpan.FromMilliseconds(400);
    // Something else read it, which may be the app's own helper or a clipboard manager that got there first. The app may still be coming.
    private static readonly TimeSpan RestoreAfterOther = TimeSpan.FromMilliseconds(1200);
    private static readonly TimeSpan ModifiersWithin = TimeSpan.FromMilliseconds(1000);

    // The clipboard needs a window and a thread that is never busy: apps wait on it while they paste.
    private readonly Dispatcher _dispatcher;
    private readonly SemaphoreSlim _oneAtATime = new(1);
    private HwndSource _window = null!;
    private string _promised = "";
    private TaskCompletionSource<int>? _taken; // by which process
    private ClipboardSnapshot? _toRestore;

    public TextPaster()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            _window = new HwndSource(new HwndSourceParameters("pod clipboard") { ParentWindow = MessageOnly, WindowStyle = 0 });
            _window.AddHook(OnMessage);
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "Pasting" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = ready.Task.Result;
    }

    // Looks at where the text will go while the words are still being worked out, because some apps are slow to answer.
    internal static Task<PasteTarget> LookAsync() => Task.Run(PasteTarget.Look);

    // Returns as soon as an app has taken the text. The old clipboard comes back shortly after.
    internal Task<(PasteResult Result, bool IsPassword)> PasteAsync(string text, Task<PasteTarget> looked) => _dispatcher.InvokeAsync(async () =>
    {
        await _oneAtATime.WaitAsync();
        bool restoring = false;
        try
        {
            var target = await looked;
            // Moved to another window since.
            if (target.Window != GetForegroundWindow()) target = await LookAsync();
            if (target.Nowhere || !await ModifiersUpAsync()) return (PasteResult.Nowhere, target.IsPassword);

            if (!Promise(text))
            {
                // What's on the clipboard can't be put back, or another app won't let go of it. Typing leaves it alone.
                KeySender.Type(text);
                return (PasteResult.Pasted, target.IsPassword);
            }
            restoring = true;
            KeySender.Send(target.Keys);
            bool taken = await Task.WhenAny(_taken!.Task, Task.Delay(GiveUpAfter)) == _taken.Task;
            _ = RestoreLaterAsync(!taken ? TimeSpan.Zero : _taken.Task.Result == ProcessOf(target.Window) ? RestoreAfter : RestoreAfterOther);
            return (taken ? PasteResult.Pasted : PasteResult.Nowhere, target.IsPassword);
        }
        finally { if (!restoring) _oneAtATime.Release(); }
    }).Task.Unwrap();

    // For the Copy button: stays on the clipboard like any other copy.
    public Task<bool> CopyAsync(string text) => _dispatcher.InvokeAsync(() =>
    {
        if (!Open()) return false;
        try
        {
            _toRestore = null;
            EmptyClipboard();
            return SetClipboardData(ClipboardSnapshot.UnicodeText, ClipboardSnapshot.TextMemory(text)) != 0;
        }
        finally { CloseClipboard(); }
    }).Task;

    private async Task RestoreLaterAsync(TimeSpan wait)
    {
        try { await Task.Delay(wait); Restore(); }
        finally { _oneAtATime.Release(); }
    }

    private bool Promise(string text)
    {
        if (!Open()) return false;
        try
        {
            if (ClipboardSnapshot.Take() is not { } old) return false;
            (_promised, _taken, _toRestore) = (text, new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously), old);
            EmptyClipboard(); // makes this window the owner
            SetClipboardData(ClipboardSnapshot.UnicodeText, 0);
            ClipboardSnapshot.KeepOutOfHistory();
            return true;
        }
        finally { CloseClipboard(); }
    }

    private void Restore()
    {
        var old = _toRestore;
        _toRestore = null;
        // Someone else owns it: something new was copied meanwhile, and that wins.
        if (old == null || GetClipboardOwner() != _window.Handle || !Open()) return;
        try { EmptyClipboard(); old.Put(); }
        finally { CloseClipboard(); _promised = ""; }
    }

    private static int ProcessOf(nint window) => window != 0 && GetWindowThreadProcessId(window, out int id) != 0 ? id : -1;

    private nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message == RenderFormat)
        {
            // The app that is pasting has the clipboard open and is waiting.
            if (w == (nint)ClipboardSnapshot.UnicodeText) SetClipboardData(ClipboardSnapshot.UnicodeText, ClipboardSnapshot.TextMemory(_promised));
            _taken?.TrySetResult(ProcessOf(GetOpenClipboardWindow()));
            handled = true;
        }
        else if (message == RenderAllFormats) handled = true; // Restore has already run by the time the window closes.
        return 0;
    }

    // Another app may be using the clipboard for a moment.
    private bool Open()
    {
        for (int i = 0; i < 10; i++)
        {
            if (OpenClipboard(_window.Handle)) return true;
            Thread.Sleep(15);
        }
        return false;
    }

    private static async Task<bool> ModifiersUpAsync()
    {
        for (long until = Environment.TickCount64 + (long)ModifiersWithin.TotalMilliseconds; Environment.TickCount64 < until; await Task.Delay(15))
            if (!KeySender.AnyModifierDown()) return true;
        return false;
    }

    public void Dispose()
    {
        // Not for long: an app that hangs while handing over the clipboard mustn't hang pod too.
        try { _dispatcher.Invoke(() => { Restore(); _window.Dispose(); }, DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(1)); }
        catch (TimeoutException) { }
        _dispatcher.InvokeShutdown();
    }
}
