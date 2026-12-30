using AgyPet.Native;

namespace AgyPet.Modules.Music;

// The output row: which outputs are connected, and switching the whole PC to another one, as the taskbar does.
public sealed partial class MusicModule
{
    public static readonly TimeSpan NewsTime = TimeSpan.FromSeconds(2.5);

    private IReadOnlyList<AudioOutput> _outputs = [];
    private bool _switching;
    public bool IsSwitching => _switching;
    private string? _picked; // The one that was clicked, while the sound is on its way.
    private bool _followDefault; // The app is silent, and its last output is no longer where it will play.
    private string? _news;
    private TimeSpan _newsUntil;

    public IReadOnlyList<AudioOutput> Outputs => IsDemo ? _demoOutputs : _outputs;
    public string? OutputInUse => IsDemo ? _demoOutput : _picked ?? _deviceId;
    // What the volume pill says for a moment: something that just connected, or that switching failed.
    private string? News => _news;

    private void Say(string news)
    {
        _news = news; _newsUntil = Services.Clock() + NewsTime;
        Publish(); Schedule();
    }

    private void ExpireNews() { if (_news != null && Services.Clock() >= _newsUntil) _news = null; }

    // After reading the volume, while someone's looking.
    private void RefreshOutputs(string? before)
    {
        var outputs = Services.ListOutputs();
        var now = outputs.FirstOrDefault(o => o.Id == _deviceId);
        // Windows moved the sound to something that wasn't there a second ago.
        if (now != null && before != null && before != _deviceId && !_switching && _outputs.Count > 0 && _outputs.All(o => o.Id != now.Id)) (_news, _newsUntil) = (now.Name, Services.Clock() + NewsTime);
        _outputs = outputs;
    }

    public async void SwitchOutput(string id)
    {
        if (IsDemo) { _demoOutput = id; Publish(); return; }
        if (_switching || id == _deviceId || _outputs.All(o => o.Id != id)) return;
        int generation = _generation;
        (_switching, _picked, _news) = (true, id, null);
        bool moved = false;
        try
        {
            Publish(); // Boost lets go first, so the old output gets its volume back.
            for (int i = 0; i < 120 && _boost?.Running == true; i++) await Services.Delay(TimeSpan.FromMilliseconds(50));
            if (_boost?.Running != true && await Task.Run(() => Services.SwitchOutput(id)))
            {
                _followDefault = true;
                // It takes a moment. An app that Windows has pinned to one output never follows.
                for (int i = 0; i < 20 && !moved; i++)
                {
                    if (i > 0) await Services.Delay(TimeSpan.FromMilliseconds(100));
                    if (generation != _generation) return;
                    RefreshAudio();
                    moved = _deviceId == id;
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { AgyPet.Utils.CrashLog.Write("SwitchOutput", ex); }
        finally { (_switching, _picked) = (false, null); }
        if (generation != _generation) return;
        if (moved) { Publish(); Schedule(); }
        else Say("Couldn't switch");
    }

    // From dragging. Below 100 % there's nothing to boost.
    public void SetVolume(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (IsDemo ? _demoVolume == null : _volume == null || string.IsNullOrEmpty(_deviceId)) return;
        var now = (IsDemo ? _demoVolume : _volume)!;
        bool unmute = now.Muted && percent > now.Percent;
        var next = new OutputVolume(percent, now.Muted && !unmute);
        if (IsDemo)
        {
            _demoVolume = next;
            if (percent < 100 && _demoBoost != null) _demoBoost = new(0);
        }
        else
        {
            if (percent < 100) SetBoostLevel(_deviceId!, 0);
            if (Services.SetDeviceVolume(_deviceId!, percent, unmute)) _volume = next;
        }
        Publish();
    }

    public void ChangeVolume(int deltaPoints)
    {
        if (CurrentVolume is not { } now) return;
        int next = Math.Clamp(now.Percent + deltaPoints, 0, 100);
        if (deltaPoints > 0 && now.Muted && !IsDemo)
        {
            // Scrolling up always unmutes, even at 100 %.
            if (!string.IsNullOrEmpty(_deviceId) && Services.SetDeviceVolume(_deviceId, next, true)) _volume = new(next, false);
            Publish();
            return;
        }
        if (IsDemo) { _demoVolume = new(next, now.Muted && deltaPoints <= 0); if (next < 100 && _demoBoost != null) _demoBoost = new(0); Publish(); return; }
        SetVolume(next);
    }
}
