using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AgyPet.Modules;

namespace AgyPet.Controls;

public sealed class PodLauncherView : Border
{
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false };
    private readonly StackPanel _frame = new();
    private readonly StackPanel _navigation = new() { Orientation = Orientation.Horizontal, Height = 24 };
    private readonly Button _back;
    private readonly Border _accessSurface = new() { CornerRadius = PodVisualSpec.CardCorners };
    private readonly ScrollViewer _accessScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private string? _selectedId;
    private FrameworkElement? _accessView;
    private string[] _catalogueIds = Array.Empty<string>();

    public event Action<string>? ModuleSelected;
    public event Action? BackRequested;
    public event Action? CloseRequested;
    public bool IsExpanded { get; private set; }
    public bool HasTooltipOpen { get; private set; }
    public FrameworkElement? AccessView => _accessView;

    public PodLauncherView()
    {
        Background = Brushes.Black;
        CornerRadius = PodVisualSpec.ShellCorners;
        Padding = new Thickness(3);
        _back = NavButton("‹", "All modules", () => BackRequested?.Invoke());
        _navigation.Children.Add(_back);
        _navigation.Children.Add(NavButton("×", "Close modules", () => CloseRequested?.Invoke()));
        _scroll.Content = _row;
        var catalogue = new DockPanel();
        var previous = NavButton("‹", "Previous modules", () => _scroll.ScrollToHorizontalOffset(_scroll.HorizontalOffset - 43));
        var next = NavButton("›", "Next modules", () => _scroll.ScrollToHorizontalOffset(_scroll.HorizontalOffset + 43));
        previous.Name = "PreviousModules";
        next.Name = "NextModules";
        DockPanel.SetDock(previous, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        catalogue.Children.Add(previous);
        catalogue.Children.Add(next);
        catalogue.Children.Add(_scroll);
        Catalogue = catalogue;
        _accessSurface.Child = _accessScroll;
        _frame.Children.Add(_navigation);
        _frame.Children.Add(catalogue);
        _frame.Children.Add(_accessSurface);
        Child = _frame;
        AddHandler(ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler((_, _) => HasTooltipOpen = true));
        AddHandler(ToolTipService.ToolTipClosingEvent, new ToolTipEventHandler((_, _) => HasTooltipOpen = false));
    }

    private DockPanel Catalogue { get; }

    private static Button NavButton(string label, string name, Action click)
    {
        var button = new Button { Content = new TextBlock { Text = label, Foreground = Brushes.White, FontSize = 16 }, Width = 24, Height = 24, FontSize = 16,
            Foreground = Brushes.White, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand, ToolTip = name };
        // Avoid inheriting an action style intended for coloured module cards.
        button.Template = new ControlTemplate(typeof(Button)) { VisualTree = ButtonTree() };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    private static FrameworkElementFactory ButtonTree()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        return border;
    }

    public void ShowCatalogue(IReadOnlyList<IPodCardModule> modules, double maxWidth)
    {
        _selectedId = null;
        _accessView = null;
        _accessScroll.Content = null;
        IsExpanded = false;
        _navigation.Visibility = Visibility.Collapsed;
        _accessSurface.Visibility = Visibility.Collapsed;
        Catalogue.Visibility = Visibility.Visible;
        double idealWidth = 6 + 40 * modules.Count + 3 * Math.Max(0, modules.Count - 1);
        bool overflow = idealWidth > maxWidth;
        Catalogue.Children[0].Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
        Catalogue.Children[1].Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
        Width = Math.Min(idealWidth, maxWidth);
        var ids = modules.Select(m => m.Id).ToArray();
        if (_catalogueIds.SequenceEqual(ids))
        {
            for (int i = 0; i < modules.Count; i++)
            {
                var button = (Button)_row.Children[i];
                var access = modules[i] as IPodModuleAccess;
                button.Background = new SolidColorBrush(access?.LauncherColor ?? Color.FromRgb(237, 237, 237));
                ((System.Windows.Shapes.Path)button.Content).Data = access?.LauncherIcon ?? MaterialSymbols.Today;
            }
            return;
        }
        _catalogueIds = ids;
        _row.Children.Clear();
        foreach (var module in modules)
        {
            var access = module as IPodModuleAccess;
            var button = new Button { Width = 40, Height = 40, Margin = new Thickness(_row.Children.Count == 0 ? 0 : 3, 0, 0, 0),
                Background = new SolidColorBrush(access?.LauncherColor ?? Color.FromRgb(237, 237, 237)),
                ToolTip = module.Name, Cursor = System.Windows.Input.Cursors.Hand };
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, PodVisualSpec.CardCorners);
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
                { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            button.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            button.Content = new System.Windows.Shapes.Path { Width = 24, Height = 24, Stretch = Stretch.Uniform,
                Fill = Brushes.Black, Data = access?.LauncherIcon ?? MaterialSymbols.Today };
            AutomationProperties.SetName(button, $"Open {module.Name}");
            button.Click += (_, _) => ModuleSelected?.Invoke(module.Id);
            _row.Children.Add(button);
        }
        _scroll.ScrollToLeftEnd();
    }

    public void ShowModule(IPodCardModule module, bool expanded, double maxWidth, double maxHeight)
    {
        IsExpanded = expanded;
        Catalogue.Visibility = Visibility.Collapsed;
        _navigation.Visibility = Visibility.Visible;
        _accessSurface.Visibility = Visibility.Visible;
        Width = Math.Min(PodVisualSpec.GetNormalShellWidth(module.NormalSize), maxWidth);
        _accessSurface.Background = new SolidColorBrush((module as IPodModuleAccess)?.LauncherColor ?? Color.FromRgb(237, 237, 237));
        if (_selectedId != module.Id || _accessView == null)
        {
            _selectedId = module.Id;
            _accessView = (module as IPodModuleAccess)?.CreateAccessView() ?? new ModuleAccessView();
            _accessScroll.Content = _accessView;
        }
        if (module is IPodModuleAccess access) access.ApplyAccessContent(_accessView, expanded);
        else if (_accessView is ModuleAccessView fallback)
            fallback.Apply(MaterialSymbols.Today, module.Name, "Open module settings", module.Description, expanded,
                ("Settings", () => MainWindow.Instance?.OpenSettingsWindow("modules")));
        _accessScroll.MaxHeight = Math.Max(40, maxHeight - 30);
        _accessView.Measure(new Size(Math.Max(1, Width - 6), double.PositiveInfinity));
        _accessSurface.Height = expanded ? double.NaN : 40;
        _accessScroll.VerticalScrollBarVisibility = expanded ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }
}
