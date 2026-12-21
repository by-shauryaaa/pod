using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using AgyPet.Modules.CaptivePortal;

namespace AgyPet.Controls;

// Wi-Fi sign-in card at the M preset (150 DIP): 24 icon slot, 102-wide text column, 134-wide body.
public sealed class CaptivePortalCardView : Grid
{
    public const double CardWidth = PodVisualSpec.CardWidthMedium;
    public const double BodyWidth = CardWidth - 16;
    public const double TextColumnWidth = BodyWidth - PodVisualSpec.ModuleIconSize - PodVisualSpec.HeaderIconGap;

    private readonly Grid _normal = new();
    private readonly StackPanel _expanded = new();

    private readonly Path _normalIcon = Icon();
    private readonly TextBlock _normalTitle = Text(PodVisualSpec.TitleLineHeight, FontWeights.SemiBold, 12);
    private readonly TextBlock _normalSubtitle = Text(PodVisualSpec.BodyLineHeight, FontWeights.Medium, 10);

    private readonly Path _expandedIcon = Icon();
    private readonly TextBlock _expandedTitle = Text(PodVisualSpec.TitleLineHeight, FontWeights.SemiBold, 12);
    private readonly TextBlock _expandedSubtitle = Text(PodVisualSpec.BodyLineHeight, FontWeights.Medium, 10);

    private readonly TextBlock _descSentence = DescriptionText(10, 13, TextWrapping.Wrap);
    private readonly TextBlock _descHost = DescriptionText(10, 13, TextWrapping.NoWrap);

    private readonly TextBlock _disconnectLabel = ButtonLabel();
    private readonly Button _disconnectButton = new() { Height = PodVisualSpec.ButtonHeight };

    public event Action? DisconnectPressed;

    public string Title => _normalTitle.Text;
    public string Subtitle => _normalSubtitle.Text;
    public string ExpandedTitle => _expandedTitle.Text;
    public string DisconnectLabel => _disconnectLabel.Text;
    public string PrimaryLabel => _disconnectLabel.Text;
    public string DisplayHost => _descHost.Text;

    public CaptivePortalCardView()
    {
        Width = CardWidth;

        _normal.Margin = PodVisualSpec.CollapsedPadding;
        _normal.Children.Add(CreateHeader(_normalIcon, _normalTitle, _normalSubtitle, 30));

        _expanded.Margin = PodVisualSpec.ExpandedPadding;
        _expanded.Children.Add(CreateHeader(_expandedIcon, _expandedTitle, _expandedSubtitle, 29));

        _descSentence.Margin = PodVisualSpec.SectionTopMargin;
        _expanded.Children.Add(_descSentence);

        _descHost.Margin = new Thickness(0, 2, 0, 0);
        _descHost.TextTrimming = TextTrimming.CharacterEllipsis;
        _expanded.Children.Add(_descHost);

        _disconnectButton.Width = BodyWidth;
        _disconnectButton.SetResourceReference(StyleProperty, "PodSecondaryButtonStyle");
        _disconnectButton.Content = _disconnectLabel;
        _disconnectButton.Margin = PodVisualSpec.SectionTopMargin;
        _disconnectButton.Click += (_, _) => DisconnectPressed?.Invoke();
        _expanded.Children.Add(_disconnectButton);

        Children.Add(_normal);
        Children.Add(_expanded);
    }

    private static Path Icon() => new()
    {
        Width = PodVisualSpec.ModuleIconSize,
        Height = PodVisualSpec.ModuleIconSize,
        Stretch = Stretch.Uniform,
        Fill = Brushes.Black,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static TextBlock Text(double height, FontWeight weight, double fontSize)
    {
        var text = new TextBlock
        {
            Height = height,
            FontSize = fontSize,
            FontWeight = weight,
            Foreground = Brushes.Black,
            LineHeight = height,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        return text;
    }

    private static TextBlock DescriptionText(double size, double lineHeight, TextWrapping wrapping)
    {
        var text = new TextBlock
        {
            FontSize = size,
            LineHeight = lineHeight,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            FontWeight = FontWeights.Medium,
            TextWrapping = wrapping,
            Foreground = Brushes.Black
        };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        return text;
    }

    private static TextBlock ButtonLabel()
    {
        var label = new TextBlock
        {
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.Black,
            LineHeight = 13,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            TextAlignment = TextAlignment.Center
        };
        label.SetResourceReference(TextBlock.FontFamilyProperty, "Geist");
        return label;
    }

    private static Grid CreateHeader(Path icon, TextBlock title, TextBlock subtitle, double height)
    {
        var grid = new Grid { Height = height };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = PodVisualSpec.ModuleIconColumn });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = PodVisualSpec.HeaderGapColumn });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TextColumnWidth) });
        grid.Children.Add(icon);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(title);
        stack.Children.Add(subtitle);
        Grid.SetColumn(stack, 2);
        grid.Children.Add(stack);
        return grid;
    }

    public void Apply(PortalState state, string networkName, string displayHost, bool expanded, bool privacy, bool isWlan = true)
    {
        _normal.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        _expanded.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;

        string displayNetwork = privacy
            ? (isWlan ? "Wi-Fi" : "Network")
            : (string.IsNullOrWhiteSpace(networkName) ? (isWlan ? "Wi-Fi" : "Network") : networkName);
        _normalSubtitle.Text = _expandedSubtitle.Text = displayNetwork;

        var icon = state switch
        {
            PortalState.Connected or PortalState.Online => MaterialSymbols.Wifi,
            PortalState.SignInNeeded or PortalState.SigningIn => MaterialSymbols.WifiLock,
            _ => MaterialSymbols.WifiOff
        };
        _normalIcon.Data = _expandedIcon.Data = icon;
        _normalIcon.Opacity = _expandedIcon.Opacity = state == PortalState.SigningIn ? 0.6 : 1.0;

        string title = state switch
        {
            PortalState.SigningIn => "Signing in…",
            PortalState.Connected => "Connected",
            _ => isWlan ? "Sign in to Wi-Fi" : "Sign in to network"
        };
        _normalTitle.Text = _expandedTitle.Text = title;

        _descSentence.Text = state switch
        {
            PortalState.Connected => "Connected to the internet.",
            PortalState.SigningIn => "Finish signing in in your browser.",
            _ => "Open browser and connect to this network"
        };

        if (state == PortalState.Connected)
        {
            _disconnectButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            _disconnectButton.Visibility = Visibility.Visible;
            string buttonText = isWlan ? "Disconnect" : "Hide";
            _disconnectLabel.Text = buttonText;
            AutomationProperties.SetName(_disconnectButton, isWlan ? "Disconnect from Wi-Fi" : "Hide until the network changes");
        }

        bool showHost = !privacy && !string.IsNullOrWhiteSpace(displayHost) && state != PortalState.Connected;
        _descHost.Visibility = showHost ? Visibility.Visible : Visibility.Collapsed;
        _descHost.Text = showHost ? displayHost : string.Empty;
        _descHost.ToolTip = showHost ? displayHost : null;
    }
}
