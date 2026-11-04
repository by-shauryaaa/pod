using System;
using System.Windows;
using System.Windows.Media;
using AgyPet.Controls;
using AgyPet.Modules.Minis;

namespace AgyPet.Modules.CaptivePortal;

public sealed class WifiMini : IMiniProvider
{
    public const string Id = "captiveportal.wifi";

    private readonly CaptivePortalModule _module;
    private string _lastSignature = "";

    public WifiMini(CaptivePortalModule module)
    {
        _module = module;
    }

    public string MiniId => Id;
    public string MiniName => "Wi-Fi";
    public string MiniDescription => "Whether you're online, and the network's name";
    public Geometry MiniIcon => _module.IsInternetConnected ? MaterialSymbols.WifiLock : MaterialSymbols.WifiAlert;
    public bool DefaultEnabled => false;
    public bool IsExpandable => false;

    public event EventHandler? MiniPresentationChanged;

    public MiniPresentation MiniPresentation
    {
        get
        {
            if (!_module.IsEnabled) return MiniPresentation.Hidden;
            bool connected = _module.IsInternetConnected;
            Color surface = connected ? PodVisualSpec.Malachite : PodVisualSpec.Canary;
            Geometry icon = connected ? MaterialSymbols.WifiLock : MaterialSymbols.WifiAlert;
            string text = connected
                ? (_module.IsPrivacy ? "Connected" : _module.NetworkName)
                : "Not connected";
            return new MiniPresentation(true, icon, text, surface);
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
            try { _module.Services.OpenUri("ms-availablenetworks:"); }
            catch { }
        }
    }

    public FrameworkElement? CreateExpandedView() => null;
    public void ApplyExpanded(FrameworkElement view) { }
    public void SetMiniExpanded(bool expanded) { }
    public void SetMiniShowing(bool showing) { }
}
