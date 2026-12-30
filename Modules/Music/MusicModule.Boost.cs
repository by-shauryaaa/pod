using AgyPet.Boost;
using AgyPet.Config;
using AgyPet.Controls;

namespace AgyPet.Modules.Music;

// Volume boost: makes the playing app louder than Windows' 100 %. The card's button and Settings → Music turn it on for one output.
public sealed partial class MusicModule
{
    private VolumeBoost? _boost;
    public static bool BoostSupported => VolumeBoost.Supported;

    private void StartBoost()
    {
        _boost = Services.CreateBoost();
        _boost.Changed += BoostChanged;
        _boost.Start();
    }

    private void StopBoost()
    {
        if (_boost == null) return;
        _boost.Changed -= BoostChanged; _boost.Dispose(); _boost = null;
    }

    private void BoostChanged() => _dispatcher?.BeginInvoke(() => { if (_started) { Publish(); StatusChanged?.Invoke(this, EventArgs.Empty); } });

    // What the boost should do now. Called whenever something on the card may have changed.
    private void WantBoost()
    {
        if (_boost == null) return;
        var s = _tracker.State; // Never the demo.
        if (!_active || !BoostSupported || Settings.BoostOutputs.Count == 0 || s.Form == NowPlayingForm.Hidden || s.AppId.Length == 0) { _boost.Want(BoostWish.Nothing); return; }
        try { FindAudioApp(s.AppId + "\u001f" + s.Track.Title, s); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { _audioApp = null; }
        _boost.Want(new(s.AppId, _audioApp, s.Form is NowPlayingForm.Playing or NowPlayingForm.Next, Settings.BoostOutputs.ToArray(), MusicSettings.BoostGain(Settings.BoostLevel)));
    }

    private bool BoostOnFor(string deviceId) => Settings.BoostOutputs.Contains(deviceId, StringComparer.OrdinalIgnoreCase);

    // The card's button. Null hides it.
    private MusicBoost? CurrentBoost => IsDemo ? (_demoExpanded ? _demoBoost : null)
        : !BoostSupported || string.IsNullOrEmpty(_deviceId) ? null
        : new(BoostOnFor(_deviceId), BoostOnFor(_deviceId) ? _boost?.Status.Reason : null);

    public void ToggleBoost()
    {
        if (IsDemo) { if (_demoBoost != null) _demoBoost = new(!_demoBoost.On, null); Publish(); return; }
        if (!string.IsNullOrEmpty(_deviceId)) SetBoost(_deviceId, !BoostOnFor(_deviceId));
    }

    public void SetBoost(string deviceId, bool on) => SettingsService.Instance.UpdateMusic(m =>
    {
        m.BoostOutputs.RemoveAll(o => string.Equals(o, deviceId, StringComparison.OrdinalIgnoreCase));
        if (on) m.BoostOutputs.Add(deviceId);
    });

    // For Settings: the output the playing app uses, or the default one, and whether boost is on for it.
    public (string Id, string Name, bool On, string? Problem)? BoostOutput()
    {
        try
        {
            var audio = Services.ReadAudio(_audioApp);
            if (string.IsNullOrEmpty(audio.DeviceId)) return null;
            string name = audio.Device ?? "this output";
            int bracket = name.IndexOf(" (", StringComparison.Ordinal);
            bool on = BoostOnFor(audio.DeviceId);
            return (audio.DeviceId, bracket > 0 ? name[..bracket] : name, on, on ? _boost?.Status.Reason : null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }
}
