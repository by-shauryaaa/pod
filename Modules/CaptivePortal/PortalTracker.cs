using System;
using System.Collections.Generic;
using Windows.Networking.Connectivity;

namespace AgyPet.Modules.CaptivePortal;

public enum PortalState
{
    Online,
    FindingPortal,
    SignInNeeded,
    SigningIn,
    Connected,
    HiddenByUser
}

public sealed class PortalTracker
{
    public static readonly TimeSpan FlashDuration = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan SigningInTimeout = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan RetryDelay1 = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan RetryDelay2 = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan PostClickProbeDelay1 = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan PostClickProbeDelay2 = TimeSpan.FromSeconds(30);

    private NetworkSnapshot _currentSnapshot = NetworkSnapshot.None;
    private string? _currentProfileId;
    private string? _hiddenProfileId;
    private Uri? _portalUrl;
    private TimeSpan? _detectionTime;
    private TimeSpan? _connectedUntil;
    private TimeSpan? _signingInUntil;
    private TimeSpan? _nextRetryTime;
    private Queue<TimeSpan>? _postClickProbeTimes;
    private int _retryCount;
    private int _probeSequence;

    public PortalState State { get; private set; } = PortalState.Online;
    public NetworkConnectivityLevel Level => _currentSnapshot.Level;
    public Uri? PortalUrl => _portalUrl ?? (_currentSnapshot.Level == NetworkConnectivityLevel.ConstrainedInternetAccess ? PortalUrlRules.FallbackUri : null);
    public string DisplayHost => PortalUrl != null ? PortalUrlRules.GetDisplayHost(PortalUrl) : string.Empty;
    public string NetworkName => !string.IsNullOrEmpty(_currentSnapshot.DisplayName) ? _currentSnapshot.DisplayName : (_currentSnapshot.IsWlan ? "Wi-Fi" : "Network");
    public bool IsWlan => _currentSnapshot.IsWlan;
    public int Sequence => _probeSequence;
    public bool ProbeDue { get; private set; }

    public bool ConsumeProbeDue()
    {
        bool due = ProbeDue;
        ProbeDue = false;
        return due;
    }

    public void Network(NetworkSnapshot snapshot, TimeSpan now)
    {
        var prevSnapshot = _currentSnapshot;
        _currentSnapshot = snapshot;

        if (snapshot.Level == NetworkConnectivityLevel.ConstrainedInternetAccess)
        {
            // If hidden by user for this profile, stay hidden
            if (_hiddenProfileId != null && string.Equals(_hiddenProfileId, snapshot.ProfileId, StringComparison.Ordinal))
            {
                State = PortalState.HiddenByUser;
                ProbeDue = false;
                return;
            }

            // Same profile and already active
            if (_currentProfileId != null && string.Equals(_currentProfileId, snapshot.ProfileId, StringComparison.Ordinal))
            {
                if (State is PortalState.SignInNeeded or PortalState.SigningIn or PortalState.FindingPortal)
                {
                    return;
                }
            }

            // New profile or newly constrained
            _currentProfileId = snapshot.ProfileId;
            _probeSequence++;
            _retryCount = 0;
            _nextRetryTime = null;
            _postClickProbeTimes = null;
            _connectedUntil = null;
            _signingInUntil = null;
            _portalUrl = null;
            _detectionTime = now;
            State = PortalState.FindingPortal;
            ProbeDue = true;
        }
        else if (snapshot.Level == NetworkConnectivityLevel.InternetAccess)
        {
            // Transition from shown card to online on the same network -> green Connected flash!
            // A move from Constrained to another network (different profile) skips the flash and just hides.
            bool sameProfile = _currentProfileId != null && string.Equals(_currentProfileId, snapshot.ProfileId, StringComparison.Ordinal);
            if (sameProfile && State is PortalState.SignInNeeded or PortalState.SigningIn)
            {
                State = PortalState.Connected;
                _connectedUntil = now + FlashDuration;
            }
            else
            {
                State = PortalState.Online;
                _connectedUntil = null;
            }

            _currentProfileId = snapshot.ProfileId;
            _probeSequence++;
            _nextRetryTime = null;
            _postClickProbeTimes = null;
            _signingInUntil = null;
            ProbeDue = false;
        }
        else
        {
            // Disconnected, LocalAccess, None, or no profile
            // Disconnect clears the hidden profile state
            _hiddenProfileId = null;
            State = PortalState.Online;
            _currentProfileId = snapshot.ProfileId;
            _probeSequence++;
            _connectedUntil = null;
            _signingInUntil = null;
            _nextRetryTime = null;
            _postClickProbeTimes = null;
            _portalUrl = null;
            ProbeDue = false;
        }
    }

    public void ProbeResult(PortalProbeResult result, int sequence, TimeSpan now)
    {
        if (sequence != _probeSequence)
        {
            // Stale probe from a previous network change
            return;
        }

        if (result.Status == ProbeStatus.Online)
        {
            // The network has full connectivity; Windows' level was stale
            if (State == PortalState.SigningIn)
            {
                State = PortalState.Connected;
                _connectedUntil = now + FlashDuration;
            }
            else
            {
                State = PortalState.Online;
                _connectedUntil = null;
            }
            _nextRetryTime = null;
            _postClickProbeTimes = null;
            _signingInUntil = null;
            ProbeDue = false;
            return;
        }

        if (result.Status == ProbeStatus.Portal)
        {
            _portalUrl = result.PortalUrl;
            _nextRetryTime = null;
            if (State == PortalState.FindingPortal)
            {
                State = PortalState.SignInNeeded;
            }
            return;
        }

        // Fallback status (error, timeout, 511, non-redirect 200)
        if (State == PortalState.FindingPortal)
        {
            var baseTime = _detectionTime ?? now;
            if (_retryCount == 0)
            {
                _retryCount = 1;
                _nextRetryTime = baseTime + RetryDelay1;
            }
            else if (_retryCount == 1)
            {
                _retryCount = 2;
                _nextRetryTime = baseTime + RetryDelay2;
            }
            else
            {
                // Retries exhausted -> settle on Fallback
                _portalUrl = PortalUrlRules.FallbackUri;
                _nextRetryTime = null;
                State = PortalState.SignInNeeded;
            }
        }
    }

    public void SignInClicked(TimeSpan now)
    {
        if (State is PortalState.SignInNeeded or PortalState.SigningIn)
        {
            State = PortalState.SigningIn;
            _signingInUntil = now + SigningInTimeout;
            _postClickProbeTimes = new Queue<TimeSpan>(new[]
            {
                now + PostClickProbeDelay1,
                now + PostClickProbeDelay2
            });
        }
    }

    public void Hide(TimeSpan now)
    {
        _hiddenProfileId = _currentProfileId;
        State = PortalState.HiddenByUser;
        _connectedUntil = null;
        _signingInUntil = null;
        _nextRetryTime = null;
        _postClickProbeTimes = null;
        ProbeDue = false;
    }

    public void Resumed(TimeSpan now)
    {
        // System resumed from sleep: clear hidden memory and re-probe if constrained
        _hiddenProfileId = null;
        _connectedUntil = null;
        _signingInUntil = null;
        _nextRetryTime = null;
        _postClickProbeTimes = null;

        if (_currentSnapshot.Level == NetworkConnectivityLevel.ConstrainedInternetAccess)
        {
            _probeSequence++;
            _retryCount = 0;
            _detectionTime = now;
            State = PortalState.FindingPortal;
            ProbeDue = true;
        }
    }

    public void Tick(TimeSpan now)
    {
        // Flash end
        if (State == PortalState.Connected && _connectedUntil is { } cu && now >= cu)
        {
            State = PortalState.Online;
            _connectedUntil = null;
        }

        // Signing in timeout (2 minutes)
        if (State == PortalState.SigningIn && _signingInUntil is { } su && now >= su)
        {
            State = PortalState.SignInNeeded;
            _signingInUntil = null;
            _postClickProbeTimes = null;
        }

        // Retry probe due
        if (State == PortalState.FindingPortal && _nextRetryTime is { } nrt && now >= nrt)
        {
            _nextRetryTime = null;
            ProbeDue = true;
        }

        // Post-click probe due
        if (State == PortalState.SigningIn && _postClickProbeTimes is { Count: > 0 } && now >= _postClickProbeTimes.Peek())
        {
            _postClickProbeTimes.Dequeue();
            ProbeDue = true;
        }
    }

    public TimeSpan? NextTick(TimeSpan now)
    {
        TimeSpan? next = null;

        void Consider(TimeSpan? deadline)
        {
            if (deadline == null) return;
            if (next == null || deadline.Value < next.Value)
            {
                next = deadline;
            }
        }

        if (State == PortalState.Connected)
        {
            Consider(_connectedUntil);
        }

        if (State == PortalState.SigningIn)
        {
            Consider(_signingInUntil);
            if (_postClickProbeTimes is { Count: > 0 })
            {
                Consider(_postClickProbeTimes.Peek());
            }
        }

        if (State == PortalState.FindingPortal)
        {
            Consider(_nextRetryTime);
        }

        return next;
    }
}
