using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgyPet.Controls;

public enum SignInChoice { SignIn, Disconnect, NotNow }

// The part of the open Wi-Fi sign-in card below its drawn header. Only made while the card is open.
internal sealed class SystemSignInView : StackPanel
{
    private const double HeaderHeight = 41, Edge = 8, Gap = 6;

    private readonly TextBlock _host = PodHome.Text("", 10, FontWeights.Medium);
    private readonly Border _hostPill;
    private readonly Button _disconnect;
    private readonly Grid _two = new() { Margin = new Thickness(0, Gap, 0, 0) };

    public event Action<SignInChoice>? Chosen;
    public string Host => _hostPill.Visibility == Visibility.Visible ? _host.Text : "";
    public bool OffersDisconnect => _disconnect.Visibility == Visibility.Visible;

    public SystemSignInView()
    {
        Margin = new Thickness(Edge, HeaderHeight, Edge, Edge);
        _host.HorizontalAlignment = HorizontalAlignment.Center;
        _host.Margin = new Thickness(8, 0, 8, 0);
        _hostPill = new Border { Height = 20, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(31, 0, 0, 0)),
            Margin = new Thickness(0, 0, 0, Gap), Child = _host };
        Children.Add(_hostPill);
        Children.Add(Make("Sign in", SignInChoice.SignIn, main: true));

        _disconnect = Make("Disconnect", SignInChoice.Disconnect, main: false);
        var notNow = Make("Not now", SignInChoice.NotNow, main: false);
        _two.ColumnDefinitions.Add(new ColumnDefinition());
        _two.ColumnDefinitions.Add(new ColumnDefinition());
        _disconnect.Margin = new Thickness(0, 0, 2, 0);
        Grid.SetColumn(notNow, 1);
        notNow.Margin = new Thickness(2, 0, 0, 0);
        _two.Children.Add(_disconnect);
        _two.Children.Add(notNow);
        Children.Add(_two);
    }

    // isWlan: there's nothing to disconnect on a cable.
    public void Apply(string host, bool isWlan)
    {
        _host.Text = host;
        _host.ToolTip = host;
        _hostPill.Visibility = host.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _disconnect.Visibility = isWlan ? Visibility.Visible : Visibility.Collapsed;
        _two.ColumnDefinitions[0].Width = isWlan ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ((Button)_two.Children[1]).Margin = new Thickness(isWlan ? 2 : 0, 0, 0, 0);
    }

    private Button Make(string label, SignInChoice choice, bool main)
    {
        var text = PodHome.Text(label, 10, FontWeights.SemiBold);
        text.Foreground = main ? new SolidColorBrush(PodPalette.Canary) : Brushes.Black;
        var button = new Button { Content = text, Height = PodVisualSpec.ButtonHeight, Focusable = false };
        button.SetResourceReference(StyleProperty, main ? "PodPrimaryButtonStyle" : "PodSecondaryButtonStyle");
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => Chosen?.Invoke(choice);
        return button;
    }
}
