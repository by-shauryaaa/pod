using System.Windows.Threading;
using AgyPet.Native;

namespace AgyPet.Modules.Downloads;

// Downloads only reacts to browser temp files; size events wake dormant downloads.
public sealed class DownloadFolderWatcher : FolderWatcher
{
    public DownloadFolderWatcher(string folder, Dispatcher dispatcher, Action<FolderChange> receive, Func<string, bool> shouldWake)
        : base(folder, dispatcher, path => TempFileRules.TryParse(path, out _), receive, shouldWake) { }
}
