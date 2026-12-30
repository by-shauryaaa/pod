namespace AgyPet.Modules.SystemMod;

// Which pop-up is showing and which are waiting: one per group at most. No Windows calls, and the time is passed in.
public sealed class PopQueue
{
    public static readonly TimeSpan WaitsFor = TimeSpan.FromSeconds(10), WorthReturning = TimeSpan.FromSeconds(1);

    private sealed record Waiting(SystemPop Pop, TimeSpan Since, TimeSpan Stay, TimeSpan Shown, int Order)
    {
        public bool Returns => Shown > TimeSpan.Zero;
    }

    private readonly List<Waiting> _waiting = new();
    private TimeSpan _until;
    private bool _held;
    private int _order;

    public SystemPop? Current { get; private set; }
    // When its animation began.
    public TimeSpan StartedAt { get; private set; }
    public bool IsHeld => _held;
    public int WaitingCount => _waiting.Count;

    // When something changes by itself.
    public TimeSpan? Next => Current != null && !_held ? _until : null;

    public void Add(SystemPop pop, TimeSpan now)
    {
        Tick(now);
        var spec = pop.Spec;
        _waiting.RemoveAll(w => w.Pop.Spec.Group == spec.Group);
        if (Current is not { } showing || showing.Spec.Group == spec.Group) { Show(pop, now); return; }
        if (!spec.IsKey) { _waiting.Add(new(pop, now, Stay(pop), TimeSpan.Zero, _order++)); return; }
        if (_held) return; // it would come too late
        var left = _until - now;
        if (!showing.Spec.IsKey && left > WorthReturning) _waiting.Add(new(showing, now, left, now - StartedAt, _order++));
        Show(pop, now);
    }

    // The same pop-up with newer details; its animation goes on.
    public void Update(SystemPop pop)
    {
        if (Current?.Kind == pop.Kind) Current = pop;
        for (int i = 0; i < _waiting.Count; i++)
            if (_waiting[i].Pop.Kind == pop.Kind) _waiting[i] = _waiting[i] with { Pop = pop };
    }

    // Pointed at: it stays until the pointer has left.
    public void Hold(bool on, TimeSpan now)
    {
        if (on == _held || (on && Current == null)) return;
        _held = on;
        if (!on) Close(now);
    }

    public void Close(TimeSpan now)
    {
        if (Current == null) return;
        _held = false;
        Current = null;
        ShowNext(now);
    }

    // No longer true, or switched off.
    public void Remove(Predicate<SystemPop> gone, TimeSpan now)
    {
        _waiting.RemoveAll(w => gone(w.Pop));
        if (Current is { } showing && gone(showing)) Close(now);
    }

    public bool Has(PopKind kind) => Current?.Kind == kind || _waiting.Exists(w => w.Pop.Kind == kind);

    public void Clear()
    {
        _waiting.Clear();
        (Current, _held) = (null, false);
    }

    public void Tick(TimeSpan now)
    {
        if (Current != null && !_held && now >= _until) Close(now);
    }

    private static TimeSpan Stay(SystemPop pop) => TimeSpan.FromMilliseconds(pop.Spec.StayMs);

    private void Show(SystemPop pop, TimeSpan now)
    {
        (Current, StartedAt, _until) = (pop, now, now + Stay(pop));
    }

    private void ShowNext(TimeSpan now)
    {
        _waiting.RemoveAll(w => !w.Pop.Spec.Lasts && now - w.Since > WaitsFor);
        if (_waiting.Count == 0) return;
        var next = _waiting.OrderByDescending(w => w.Returns).ThenBy(w => w.Pop.Spec.Rank).ThenBy(w => w.Order).First();
        _waiting.Remove(next);
        // One that comes back picks up where it was, so its animation doesn't play twice.
        (Current, StartedAt, _until) = (next.Pop, now - next.Shown, now + next.Stay);
    }
}
