namespace AgyPet.Modules.Downloads;

public enum DownloadState { Pending, Active, Paused, Dormant, Completed }
public enum DownloadForm { Hidden, Active, Paused, Finished }
public sealed record DownloadRow(string Id, string TempPath, string DisplayName, long Bytes, double Speed,
    DownloadState State, string? FinalPath, TimeSpan? CompletedAt, TimeSpan FirstSeen = default, TimeSpan? Duration = null);
public sealed record DownloadSnapshot(IReadOnlyList<DownloadRow> Rows, DownloadForm Form, long Bytes, double Speed, int ActivityStep)
{
    public int LiveCount => Rows.Count(r => r.State != DownloadState.Completed);
}

// Monotonic, UI-thread-owned state machine. No filesystem access or timer here.
public sealed class DownloadTracker
{
    public static readonly TimeSpan PendingFor = TimeSpan.FromSeconds(10), PausedAfter = TimeSpan.FromSeconds(10),
        DormantAfter = TimeSpan.FromMinutes(10), FlashFor = TimeSpan.FromSeconds(4), DormantProbeEvery = TimeSpan.FromSeconds(30);
    private sealed class Item
    {
        public string Id = Guid.NewGuid().ToString("N");
        public TempFileInfo Info = null!;
        public long Bytes;
        public TimeSpan FirstSeen, LastGrowth, LastProbe, StartedAt;
        public bool FromScan;
        public TimeSpan? CompletedAt, Duration;
        public DownloadState State;
        public bool HasGrowth;
        public readonly Queue<(TimeSpan Time, long Bytes)> Samples = new();
    }
    private readonly Dictionary<string, Item> _items = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<DownloadRow> _completions = new();
    private TimeSpan? _heldAt, _lastActivityTick;
    public int ActivityStep { get; private set; }
    public IEnumerable<string> DormantPaths => _items.Values.Where(i => i.State == DownloadState.Dormant).Select(i => i.Info.Path);

    public void Appeared(string path, long? size, TimeSpan now, bool fromScan = false)
    {
        if (!TempFileRules.TryParse(path, out var info)) return;
        if (_items.TryGetValue(path, out var existing) && existing.State != DownloadState.Completed) return;
        var item = new Item { Info = info, Bytes = Math.Max(0, size ?? 0), FirstSeen = now, LastGrowth = now,
            LastProbe = now, State = DownloadState.Pending, StartedAt = now, FromScan = fromScan };
        item.Samples.Enqueue((now, item.Bytes));
        _items[path] = item;
    }

    public void Sample(string path, long? size, TimeSpan now)
    {
        if (!_items.TryGetValue(path, out var item) || item.State == DownloadState.Completed) return;
        item.LastProbe = now;
        if (size is not { } bytes) { Advance(now); return; }
        if (item.Samples.Count > 0 && (now - item.Samples.Last().Time > TimeSpan.FromSeconds(5) || bytes < item.Bytes))
            item.Samples.Clear();
        bool grew = bytes > item.Bytes;
        item.Bytes = Math.Max(0, bytes);
        if (grew)
        {
            item.HasGrowth = true;
            item.LastGrowth = now;
            if (now - item.FirstSeen >= TimeSpan.FromSeconds(1)) item.State = DownloadState.Active;
            var activityTick = TimeSpan.FromSeconds(Math.Floor(now.TotalSeconds));
            if (item.State == DownloadState.Active && _lastActivityTick != activityTick)
            { ActivityStep++; _lastActivityTick = activityTick; }
        }
        if (item.State == DownloadState.Pending && item.HasGrowth && now - item.FirstSeen >= TimeSpan.FromSeconds(1)
            && now - item.LastGrowth < PausedAfter) item.State = DownloadState.Active;
        item.Samples.Enqueue((now, item.Bytes));
        while (item.Samples.Count > 6 || item.Samples.Count > 1 && now - item.Samples.Peek().Time > TimeSpan.FromSeconds(5)) item.Samples.Dequeue();
        Advance(now);
    }

    public void Renamed(string oldPath, string newPath, TimeSpan now)
    {
        if (!_items.Remove(oldPath, out var item)) { Appeared(newPath, null, now); return; }
        if (item.State == DownloadState.Completed) { _items[oldPath] = item; return; }
        if (TempFileRules.TryParse(newPath, out var info))
        {
            item.Info = info;
            _items[newPath] = item;
        }
        else
        {
            item.Info = item.Info with { FinalPath = newPath, DisplayName = TempFileRules.Sanitize(System.IO.Path.GetFileName(newPath)) };
            _items[oldPath] = item;
            Complete(item, now);
        }
    }

    public void Removed(string path, TimeSpan now, bool finalExists)
    {
        if (!_items.TryGetValue(path, out var item) || item.State == DownloadState.Completed) return;
        if (finalExists && !item.Info.IsUnconfirmed) Complete(item, now);
        else _items.Remove(path);
    }

    private void Complete(Item item, TimeSpan now)
    {
        item.State = DownloadState.Completed;
        item.CompletedAt = now;
        item.Duration = item.FromScan ? null : now - item.StartedAt;
        _completions.Enqueue(Row(item));
    }

    public void Wake(string path, TimeSpan? now = null)
    {
        if (_items.TryGetValue(path, out var item) && item.State == DownloadState.Dormant)
        { item.State = DownloadState.Pending; item.FirstSeen = now ?? item.LastProbe; item.HasGrowth = false; item.Samples.Clear(); }
    }

    public void Reconcile(IEnumerable<(string Path, long? Bytes)> found, TimeSpan now, Func<string, bool> finalExists)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in found)
        {
            paths.Add(file.Path);
            if (!_items.TryGetValue(file.Path, out var tracked) || tracked.State == DownloadState.Completed) Appeared(file.Path, file.Bytes, now, true);
            else Sample(file.Path, file.Bytes, now);
        }
        foreach (var item in _items.Values.Where(i => i.State != DownloadState.Completed && !paths.Contains(i.Info.Path)).ToArray())
            Removed(item.Info.Path, now, finalExists(item.Info.FinalPath));
        Advance(now);
    }

    public IReadOnlyList<string> ProbePaths(TimeSpan now)
    {
        Advance(now);
        return _items.Values.Where(i => i.State != DownloadState.Completed
                && (i.State != DownloadState.Dormant || now - i.LastProbe >= DormantProbeEvery))
            .OrderBy(i => i.State == DownloadState.Dormant ? 1 : 0).ThenBy(i => i.LastProbe).ThenByDescending(i => i.LastGrowth)
            .Take(64).Select(i => i.Info.Path).ToArray();
    }

    public void SetHeld(bool held, TimeSpan now)
    {
        if (held && _heldAt == null) _heldAt = now;
        else if (!held && _heldAt is { } start)
        {
            foreach (var item in _items.Values.Where(i => i.CompletedAt != null))
                item.CompletedAt += now - (item.CompletedAt > start ? item.CompletedAt.Value : start);
            _heldAt = null;
        }
    }

    private void Advance(TimeSpan now)
    {
        foreach (var item in _items.Values.ToArray())
        {
            if (item.State == DownloadState.Completed)
            {
                if (_heldAt == null && now - item.CompletedAt >= FlashFor) _items.Remove(item.Info.Path);
            }
            else if (item.State == DownloadState.Pending && now - item.FirstSeen >= PendingFor) item.State = DownloadState.Dormant;
            else if (item.State == DownloadState.Active && now - item.LastGrowth >= PausedAfter) item.State = DownloadState.Paused;
            if (item.State == DownloadState.Paused && now - item.LastGrowth >= PausedAfter + DormantAfter) item.State = DownloadState.Dormant;
        }
    }

    private static DownloadRow Row(Item item)
    {
        double speed = 0;
        if (item.State == DownloadState.Active && item.Samples.Count > 1)
        {
            var first = item.Samples.Peek(); var last = item.Samples.Last();
            double seconds = (last.Time - first.Time).TotalSeconds;
            if (seconds > 0) speed = Math.Max(0, (last.Bytes - first.Bytes) / seconds);
        }
        return new(item.Id, item.Info.Path, item.Info.DisplayName, item.Bytes, speed, item.State,
            item.State == DownloadState.Completed ? item.Info.FinalPath : null, item.CompletedAt, item.FirstSeen, item.Duration);
    }

    public DownloadSnapshot Snapshot(TimeSpan now, bool showFinished = true)
    {
        Advance(now);
        var rows = _items.Values.Where(i => i.State is DownloadState.Active or DownloadState.Paused
            || showFinished && i.State == DownloadState.Completed).OrderByDescending(i => i.CompletedAt ?? i.FirstSeen).Select(Row).ToArray();
        var live = rows.Where(i => i.State != DownloadState.Completed).ToArray();
        var form = rows.Length == 0 ? DownloadForm.Hidden : live.Length == 0 ? DownloadForm.Finished
            : live.Any(i => i.State == DownloadState.Active) ? DownloadForm.Active : DownloadForm.Paused;
        return new(rows, form, (live.Length > 0 ? live : rows).Sum(i => i.Bytes), live.Sum(i => i.Speed), ActivityStep);
    }

    public TimeSpan? NextTick(TimeSpan now)
    {
        Advance(now);
        if (_items.Count == 0) return null;
        if (_items.Values.Any(i => i.State is DownloadState.Pending or DownloadState.Active or DownloadState.Paused)) return now + TimeSpan.FromSeconds(1);
        var due = _items.Values.Where(i => i.State == DownloadState.Dormant).Select(i => now + DormantProbeEvery).ToList();
        if (_heldAt == null) due.AddRange(_items.Values.Where(i => i.CompletedAt != null).Select(i => i.CompletedAt!.Value + FlashFor));
        return due.Count == 0 ? null : due.Min();
    }

    public IReadOnlyList<DownloadRow> DrainCompletions()
    { var result = _completions.ToArray(); _completions.Clear(); return result; }
    public void Dismiss(string id)
    {
        foreach (var item in _items.Values.Where(i => i.Id == id && i.State == DownloadState.Completed).ToArray()) _items.Remove(item.Info.Path);
    }
    public void Clear() { _items.Clear(); _completions.Clear(); _heldAt = _lastActivityTick = null; ActivityStep = 0; }
}
