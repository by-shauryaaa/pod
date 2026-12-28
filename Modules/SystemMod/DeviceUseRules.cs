using AgyPet.Native;

namespace AgyPet.Modules.SystemMod;

// When an app starting to use the microphone or a camera is worth a pop-up.
internal sealed class DeviceUseRules
{
    public static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(600), Quiet = TimeSpan.FromSeconds(60);

    // Every use going on now. A use that never ends, because its app crashed, stays here and is never news again.
    private HashSet<DeviceUser>? _known;
    private readonly List<(DeviceUser User, TimeSpan Due)> _new = new();
    // Until when an app is not worth mentioning again, for each device.
    private readonly Dictionary<(bool Camera, string App), TimeSpan> _quiet = new();

    public TimeSpan? Next => _new.Count == 0 ? null : _new.Min(n => n.Due);

    // Back to only remembering, for when nothing was watched for a while.
    public void Forget() { _known = null; _new.Clear(); }

    public void Read(IReadOnlyCollection<DeviceUser> users, TimeSpan now)
    {
        if (_known == null) { _known = new(users); return; }
        foreach (var ended in _known.Where(k => !users.Contains(k)).ToList())
        {
            _known.Remove(ended);
            _new.RemoveAll(n => n.User == ended);
            if (_quiet.ContainsKey((ended.Camera, ended.App))) _quiet[(ended.Camera, ended.App)] = now + Quiet;
        }
        foreach (var user in users)
            if (_known.Add(user) && !DeviceUse.IsOwn(user.App)) _new.Add((user, now + Settle));
    }

    // The app and what it uses, once it has kept using it for a moment. Two devices count together when they start together.
    public (PopKind Kind, string App)? Tick(TimeSpan now)
    {
        foreach (var old in _quiet.Where(q => now >= q.Value && _known?.Any(k => (k.Camera, k.App) == q.Key) != true).Select(q => q.Key).ToList()) _quiet.Remove(old);
        if (Next is not { } due || now < due) return null;
        string app = _new.OrderBy(n => n.User.Started).First(n => now >= n.Due).User.App;
        bool Take(bool camera)
        {
            if (_new.RemoveAll(n => n.User.App == app && n.User.Camera == camera) == 0) return false;
            bool quiet = _quiet.TryGetValue((camera, app), out var until) && now < until;
            if (!quiet) _quiet[(camera, app)] = now + Quiet;
            return !quiet;
        }
        bool mic = Take(false), cam = Take(true);
        return mic && cam ? (PopKind.MicAndCamera, app) : cam ? (PopKind.Camera, app) : mic ? (PopKind.Mic, app) : null;
    }
}
