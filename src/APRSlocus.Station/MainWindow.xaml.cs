using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using APRSlocusStation.Localization;
using APRSlocusStation.ViewModels;
using APRSlocusStation.Views;

namespace APRSlocusStation;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly Dictionary<string, UserControl> _pages = new();
    private string _currentPage = "map";

    public MainWindow()
    {
        InitializeComponent();
        var area = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(MinWidth, area.Width - 32));
        Height = Math.Min(Height, Math.Max(MinHeight, area.Height - 32));
        _vm = App.MainViewModel ?? new MainViewModel(new Services.AppServices());
        DataContext = _vm;

        _pages["map"] = new MapPage { DataContext = _vm };
        _pages["stations"] = new StationsPage { DataContext = _vm };
        _pages["messages"] = new MessagesPage { DataContext = _vm };
        _pages["packets"] = new PacketsPage { DataContext = _vm };
        _pages["modem"] = new ModemPage { DataContext = _vm };
        _pages["settings"] = new SettingsPage { DataContext = _vm };

        ContentHost.Content = _pages["map"];
        _vm.NavigationRequested += NavigateTo;
        Loaded += (_, _) =>
        {
            NavigateTo(string.IsNullOrWhiteSpace(_vm.Settings.Callsign) ? "settings" : "map");
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            Dispatcher.BeginInvoke(new Action(() => Loc.ApplyTo(this)), System.Windows.Threading.DispatcherPriority.Loaded);
        };
        Closing += (_, _) =>
        {
            if (ReferenceEquals(Application.Current.MainWindow, this))
            {
                _vm.PersistSettings();
                _vm.Shutdown();
            }
        };
        PreviewKeyDown += OnPreviewKeyDown;
        StateChanged += (_, _) => UpdateWindowButtons();
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null ||
            FindAncestor<TextBox>(e.OriginalSource as DependencyObject) is not null ||
            FindAncestor<ComboBox>(e.OriginalSource as DependencyObject) is not null)
            return;

        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T target) return target;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Theme_Click(object sender, RoutedEventArgs e) => _vm.ToggleTheme();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void UpdateWindowButtons()
    {
        if (MaxButton is null) return;
        MaxButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
        RootLayout.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string tag) NavigateTo(tag);
    }

    private void NavigateTo(string page)
    {
        if (!_pages.TryGetValue(page, out var view)) return;
        if (_currentPage == "settings" && page != "settings")
            _ = _vm.SaveSettingsCommand.ExecuteAsync(null);
        _currentPage = page;
        ContentHost.Content = view;
        AnimatePage(view);
        Title = "APRSlocus Station";
        Dispatcher.BeginInvoke(new Action(() => Loc.ApplyTo(view)), System.Windows.Threading.DispatcherPriority.Loaded);
        switch (page)
        {
            case "map": NavMap.IsChecked = true; break;
            case "stations": NavStations.IsChecked = true; break;
            case "messages": NavMessages.IsChecked = true; break;
            case "packets": NavPackets.IsChecked = true; break;
            case "modem": NavModem.IsChecked = true; break;
            case "settings": NavSettings.IsChecked = true; break;
        }
    }

    private static void AnimatePage(UIElement view)
    {
        view.Opacity = 0;
        var offset = new TranslateTransform(0, 8);
        view.RenderTransform = offset;
        var duration = TimeSpan.FromMilliseconds(190);
        view.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration));
        offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, duration));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.M:
                    NavigateTo("messages");
                    e.Handled = true;
                    break;
                case Key.S:
                    NavigateTo("settings");
                    e.Handled = true;
                    break;
                case Key.D1:
                    NavigateTo("map");
                    e.Handled = true;
                    break;
            }
        }
        else if (e.Key == Key.Escape)
        {
            if (ContentHost.Content is Views.MapPage) _vm.SelectedStation = null;
        }
    }

    private void ApplyDarkTitleBar()
    {
        // 无边框窗口：标题栏由应用自绘，DWM 只负责窗口阴影。
    }
}
