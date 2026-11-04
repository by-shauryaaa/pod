namespace AgyPet.Modules.Screenshots;

public enum ScreenshotForm { Hidden, One, Several }
public sealed record ScreenshotItem(string Id, string Path, string DisplayName, int Width, int Height, TimeSpan ArrivedAt);
// Items are the newest three, newest first; Count is the whole batch.
public sealed record ScreenshotSnapshot(ScreenshotForm Form, IReadOnlyList<ScreenshotItem> Items, int Count)
{
    public static ScreenshotSnapshot Empty { get; } = new(ScreenshotForm.Hidden, Array.Empty<ScreenshotItem>(), 0);
}

// Pure state machine: files settling after they appear, the visible batch, and when it hides. Single-threaded.
public sealed class ScreenshotTracker
{
    public static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(250), SettleRetry = TimeSpan.FromMilliseconds(250),
        SettleGiveUp = TimeSpan.FromSeconds(3), Visible = TimeSpan.FromSeconds(5), Linger = TimeSpan.FromSeconds(2);
    public const int ShownItems = 3, MaxBatch = 50;

    private sealed class Pending
    {
        public required TimeSpan FirstSeen;
        public TimeSpan? NextAttempt;
        public long? LastLength;
    }

    private readonly Dictionary<string, Pending> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ScreenshotItem> _batch = new();
    private TimeSpan _hideAt;
    private bool _held;
    private int _nextId;

    public IReadOnlyList<ScreenshotItem> Batch => _batch;
    public bool IsHeld => _held;

    public void Appeared(string path, TimeSpan now)
    {
        if (_pending.ContainsKey(path) || IndexOf(path) >= 0) return;
        _pending[path] = new Pending { FirstSeen = now, NextAttempt = now + SettleDelay };
    }

    // Renames inside the folder keep the screenshot; a rename to something that isn't an image drops it.
    public void Renamed(string oldPath, string newPath, bool stillImage, TimeSpan now)
    {
        if (_pending.Remove(oldPath, out var pending))
        { if (stillImage) _pending[newPath] = pending; return; }
        int index = IndexOf(oldPath);
        if (index < 0) { if (stillImage) Appeared(newPath, now); return; }
        if (stillImage) _batch[index] = _batch[index] with { Path = newPath, DisplayName = ScreenshotRules.DisplayName(newPath) };
        else Removed(oldPath);
    }

    public void Removed(string path)
    {
        _pending.Remove(path);
        int index = IndexOf(path);
        if (index >= 0) _batch.RemoveAt(index);
    }

    // Not a screenshot after all (old, too large, unreadable): forget it without showing anything.
    public void Reject(string path) => _pending.Remove(path);

    public IReadOnlyList<string> SettlePaths(TimeSpan now) =>
        _pending.Where(p => p.Value.NextAttempt is { } due && due <= now).Select(p => p.Key).ToArray();

    // A file is ready to decode once two readings 250 ms apart agree on a non-zero length.
    public bool LengthSample(string path, long? length, TimeSpan now)
    {
        if (!_pending.TryGetValue(path, out var p)) return false;
        bool stable = length is > 0 && length == p.LastLength;
        p.LastLength = length;
        if (stable) { p.NextAttempt = null; return true; }
        Retry(path, p, now);
        return false;
    }

    public void SettleFailed(string path, TimeSpan now)
    {
        if (!_pending.TryGetValue(path, out var p)) return;
        p.LastLength = null;
        Retry(path, p, now);
    }

    private void Retry(string path, Pending p, TimeSpan now)
    {
        if (now - p.FirstSeen >= SettleGiveUp) _pending.Remove(path);
        else p.NextAttempt = now + SettleRetry;
    }

    public ScreenshotItem? Settled(string path, int width, int height, TimeSpan now)
    {
        if (!_pending.Remove(path)) return null;
        Expire(now);
        var item = new ScreenshotItem("s" + ++_nextId, path, ScreenshotRules.DisplayName(path), width, height, now);
        _batch.Insert(0, item);
        if (_batch.Count > MaxBatch) _batch.RemoveAt(_batch.Count - 1);
        _hideAt = now + Visible;
        return item;
    }

    public void SetHeld(bool held, TimeSpan now)
    {
        if (_held == held) return;
        _held = held;
        if (!held && now + Linger > _hideAt) _hideAt = now + Linger;
    }

    public void Dismiss() { _batch.Clear(); _held = false; }
    public void Clear() { _pending.Clear(); Dismiss(); }

    // The batch ends when the card hides; the next screenshot starts a new one.
    public void Expire(TimeSpan now) { if (!_held && _batch.Count > 0 && now >= _hideAt) _batch.Clear(); }

    public ScreenshotSnapshot Snapshot(TimeSpan now)
    {
        if (_batch.Count == 0 || !_held && now >= _hideAt) return ScreenshotSnapshot.Empty;
        return new(_batch.Count == 1 ? ScreenshotForm.One : ScreenshotForm.Several, _batch.Take(ShownItems).ToArray(), _batch.Count);
    }

    // Null when nothing is settling and nothing is waiting to hide, so the module's timer stops.
    public TimeSpan? NextTick(TimeSpan now)
    {
        TimeSpan? next = null;
        foreach (var p in _pending.Values) if (p.NextAttempt is { } due && (next == null || due < next)) next = due;
        if (_batch.Count > 0 && !_held && (next == null || _hideAt < next)) next = _hideAt;
        return next;
    }

    private int IndexOf(string path) => _batch.FindIndex(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase));
}
