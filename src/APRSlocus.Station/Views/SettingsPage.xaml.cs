using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using APRSlocusStation.Localization;
using APRSlocusStation.ViewModels;

namespace APRSlocusStation.Views;

public partial class SettingsPage : UserControl
{
    private static readonly (string Tag, string Title, string Panel)[] Categories =
    {
        ("identity", "电台", "PanelIdentity"),
        ("location", "定位上报", "PanelLocation"),
        ("connection", "连接", "PanelConnection"),
        ("device", "设备", "PanelDevice"),
        ("display", "显示", "PanelDisplay"),
        ("advanced", "高级", "PanelAdvanced"),
        ("data", "数据", "PanelData"),
        ("about", "关于", "PanelAbout")
    };

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            HubScroll.ScrollToTop();
            UpdateSymbolDisplay();
            LoadDisplayChoices();
            Loc.ApplyTo(this);
        };
    }

    private MainViewModel? Vm => DataContext as MainViewModel;
    private bool _loadingChoices;

    private void LoadDisplayChoices()
    {
        var vm = Vm;
        if (vm is null) return;

        _loadingChoices = true;
        ThemeCombo.SelectedValue = vm.Settings.Theme;
        LanguageCombo.SelectedValue = vm.Settings.Language;
        EngineCombo.SelectedValue = vm.Settings.MapEngine;
        MapStyleCombo.SelectedValue = vm.Settings.MapStyle;
        _loadingChoices = false;
    }

    private void Theme_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingChoices || Vm is null || !ThemeCombo.IsKeyboardFocusWithin) return;
        if (ThemeCombo.SelectedValue is string theme) Vm.Settings.Theme = theme;
    }

    private void Language_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingChoices || Vm is null || !LanguageCombo.IsKeyboardFocusWithin) return;
        if (LanguageCombo.SelectedValue is string language) Vm.Settings.Language = language;
    }

    private void Engine_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingChoices || Vm is null || !EngineCombo.IsKeyboardFocusWithin) return;
        if (EngineCombo.SelectedValue is string engine) Vm.Settings.MapEngine = engine;
    }

    private void MapStyle_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingChoices || Vm is null || !MapStyleCombo.IsKeyboardFocusWithin) return;
        if (MapStyleCombo.SelectedValue is string style) Vm.Settings.MapStyle = style;
    }

    private void UpdateSymbolDisplay()
    {
        var settings = Vm?.Settings;
        if (settings is null) return;

        var table = string.IsNullOrEmpty(settings.SymbolTable) ? '/' : settings.SymbolTable[0];
        var symbol = string.IsNullOrEmpty(settings.Symbol) ? '>' : settings.Symbol[0];
        var option = SymbolCatalog.Common.FirstOrDefault(o => o.Table[0] == table && o.Symbol[0] == symbol);

        SettingsSymbolImage.Source = new BitmapImage(new Uri(
            $"pack://siteoforigin:,,,/Assets/Web/syms/{((int)table):x2}{((int)symbol):x2}.png",
            UriKind.Absolute));
        SettingsSymbolName.Text = option is null ? Loc.T("自定义图标") : Loc.T(option.Name);
        SettingsSymbolCode.Text = $"{table}{symbol}";
    }

    private void PickSymbol_Click(object sender, RoutedEventArgs e)
    {
        var settings = Vm?.Settings;
        if (settings is null) return;

        var picker = new SymbolPickerWindow(settings.SymbolTable, settings.Symbol)
        {
            Owner = Window.GetWindow(this)
        };
        if (picker.ShowDialog() != true) return;

        settings.SymbolTable = picker.ResultTable;
        settings.Symbol = picker.ResultSymbol;
        UpdateSymbolDisplay();
    }

    private void OpenCategory(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        var category = Categories.FirstOrDefault(c => c.Tag == tag);
        if (category.Panel is null) return;

        HubScroll.Visibility = Visibility.Collapsed;
        DetailHost.Visibility = Visibility.Visible;
        DetailTitle.Text = category.Title;

        foreach (var name in Categories.Select(c => c.Panel))
        {
            if (FindName(name) is FrameworkElement panel)
                panel.Visibility = Visibility.Collapsed;
        }
        if (FindName(category.Panel) is FrameworkElement target)
            target.Visibility = Visibility.Visible;
        DetailScroll.ScrollToTop();
        if (category.Tag == "identity") UpdateSymbolDisplay();
        if (category.Tag == "display") LoadDisplayChoices();
        Loc.ApplyTo(this);
        AnimateIn(DetailHost, 10, 0);
    }

    private async void Back_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            try { await Vm.SaveSettingsCommand.ExecuteAsync(null); }
            catch { }
        }
        DetailHost.Visibility = Visibility.Collapsed;
        HubScroll.Visibility = Visibility.Visible;
        HubScroll.ScrollToTop();
        AnimateIn(HubScroll, -8, 0);
    }

    private static void AnimateIn(FrameworkElement element, double offsetX, double offsetY)
    {
        element.Opacity = 0;
        var transform = new TranslateTransform(offsetX, offsetY);
        element.RenderTransform = transform;
        var duration = TimeSpan.FromMilliseconds(190);
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration));
        transform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(offsetX, 0, duration));
        transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offsetY, 0, duration));
    }
}
