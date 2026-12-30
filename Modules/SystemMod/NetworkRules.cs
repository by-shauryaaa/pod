namespace AgyPet.Modules.SystemMod;

// When "No internet" is worth saying: 5 s after losing a connection that worked, unless the PC just woke up or airplane
// mode explains it.
public sealed class NetworkRules
{
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(5), Grace = TimeSpan.FromSeconds(15);

    private bool _online, _airplane;
    private string _name = "";
    private bool _isWlan = true;
    private TimeSpan? _due;
    private TimeSpan _graceUntil;

    public TimeSpan? Next => _due;

    // signIn: connected to a network that wants a sign-in, which has its own pop-up.
    public void Network(bool online, bool signIn, string name, bool isWlan, TimeSpan now)
    {
        if (online) (_online, _name, _isWlan, _due) = (true, name, isWlan, null);
        else if (signIn) (_online, _due) = (false, null);
        else if (_online) (_online, _due) = (false, now + Settle);
    }

    public void Woke(TimeSpan now) => StartGrace(now);

    public void Airplane(bool on, TimeSpan now)
    {
        if (_airplane && !on) StartGrace(now);
        _airplane = on;
    }

    private void StartGrace(TimeSpan now)
    {
        _graceUntil = now + Grace;
        if (_due is { } due && due < _graceUntil) _due = _graceUntil;
    }

    // airplane: asked again now, in case Windows was late to say.
    public SystemPop? Tick(TimeSpan now, Func<bool> airplane)
    {
        if (_due is not { } due || now < due) return null;
        // Long overdue: the PC was asleep.
        if (now - due > Settle) { StartGrace(now); return null; }
        if (now < _graceUntil) { _due = _graceUntil; return null; }
        _due = null;
        return _airplane || airplane() ? null : new SystemPop(PopKind.NoInternet, _name, IsWlan: _isWlan);
    }
}
