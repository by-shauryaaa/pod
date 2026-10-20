using System.Collections.Concurrent;
using System.IO;
using System.Windows.Threading;

namespace AgyPet.Modules.Downloads;

public enum FolderChangeKind { Appeared, Renamed, Removed, Wake, Error }
public sealed record FolderChange(FolderChangeKind Kind, string Path = "", string? OldPath = null);

public sealed class DownloadFolderWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly Dispatcher _dispatcher;
    private readonly Action<FolderChange> _receive;
    private readonly Func<string, bool> _shouldWake;
    private readonly ConcurrentDictionary<string, byte> _wakeHints = new(StringComparer.OrdinalIgnoreCase);
    private int _wakePosted;
    private volatile bool _disposed;

    public DownloadFolderWatcher(string folder, Dispatcher dispatcher, Action<FolderChange> receive, Func<string, bool> shouldWake)
    {
        _dispatcher = dispatcher; _receive = receive; _shouldWake = shouldWake;
        _watcher = new FileSystemWatcher(folder) { IncludeSubdirectories = false, Filter = "*",
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size, InternalBufferSize = 32 * 1024 };
        _watcher.Created += (sender, e) => { if (TempFileRules.TryParse(e.FullPath, out _)) Post(new(FolderChangeKind.Appeared, e.FullPath)); };
        _watcher.Deleted += (sender, e) => { if (TempFileRules.TryParse(e.FullPath, out _)) Post(new(FolderChangeKind.Removed, e.FullPath)); };
        _watcher.Renamed += (sender, e) =>
        {
            if (TempFileRules.TryParse(e.OldFullPath, out _) || TempFileRules.TryParse(e.FullPath, out _))
                Post(new(FolderChangeKind.Renamed, e.FullPath, e.OldFullPath));
        };
        _watcher.Changed += (sender, e) =>
        {
            // Busy downloads can produce thousands of size events: discard them before dispatch.
            if (_disposed || !_shouldWake(e.FullPath)) return;
            _wakeHints[e.FullPath] = 0;
            if (Interlocked.Exchange(ref _wakePosted, 1) != 0) return;
            _dispatcher.BeginInvoke(() =>
            {
                Interlocked.Exchange(ref _wakePosted, 0);
                if (_disposed) return;
                foreach (string path in _wakeHints.Keys)
                    if (_wakeHints.TryRemove(path, out _)) _receive(new(FolderChangeKind.Wake, path));
            });
        };
        _watcher.Error += (_, _) => Post(new(FolderChangeKind.Error));
        _watcher.EnableRaisingEvents = true;
    }

    private void Post(FolderChange change) => _dispatcher.BeginInvoke(() => { if (!_disposed) _receive(change); });
    public void Dispose() { _disposed = true; _watcher.Dispose(); _wakeHints.Clear(); }
}
