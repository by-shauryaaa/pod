using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Config;
using AgyPet.Controls;
using AgyPet.Modules.Minis;

namespace AgyPet.Modules.CaptivePortal;

public sealed class WifiMini : IMiniProvider
{
    public const string Id = "captiveportal.wifi";

    private readonly WifiSignIn _module;
    private string _lastSignature = "";

    public WifiMini(WifiSignIn module)
    {
        _module = module;
    }

    public string MiniId => Id;
    public string MiniName => "Wi-Fi";
    public string MiniDescription => "Whether you're online, and the network's name";
    public Geometry MiniIcon => _module.IsInternetConnected ? MaterialSymbols.Wifi : _module.IsWaiting ? MaterialSymbols.CaptivePortal : MaterialSymbols.WifiOff;
    public bool DefaultEnabled => false;
    public bool IsExpandable => false;

    public event EventHandler? MiniPresentationChanged;

    public MiniPresentation MiniPresentation
    {
        get
        {
            if (!SettingsService.Instance.SystemModEnabled) return MiniPresentation.Hidden;
            bool connected = _module.IsInternetConnected;
            Color surface = connected ? PodVisualSpec.Malachite : PodVisualSpec.Canary;
            string text = connected
                ? (_module.IsPrivacy ? "Connected" : _module.NetworkName)
                : _module.IsWaiting ? "Sign in" : "Not connected";
            return new MiniPresentation(true, MiniIcon, text, surface);
        }
    }

    public void NotifyChanged()
    {
        var pres = MiniPresentation;
        string sig = $"{pres.Visible}|{pres.Text}|{pres.Surface}";
        if (sig != _lastSignature)
        {
            _lastSignature = sig;
            MiniPresentationChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void OnMiniClicked()
    {
        if (!_module.IsInternetConnected && _module.PortalUrl != null)
        {
            _module.OpenPortal();
        }
        else
        {
            _module.OpenNetworks();
        }
    }

    public FrameworkElement? CreateExpandedView() => null;
    public void ApplyExpanded(FrameworkElement view) { }
    public void SetMiniExpanded(bool expanded) { }
    public void SetMiniShowing(bool showing) { }
}
