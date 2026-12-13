using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace APRSlocusStation.Views;

public partial class SymbolPickerWindow : Window
{
    private readonly List<SymbolOption> _all = SymbolCatalog.Common.ToList();
    private SymbolOption? _selected;

    public SymbolPickerWindow(string table = "/", string symbol = ">")
    {
        InitializeComponent();
        _selected = _all.FirstOrDefault(o => o.Table == table && o.Symbol == symbol);
        RefreshList();
        if (_selected is not null) SymbolList.SelectedItem = _selected;
        UpdateCurrent();
        Loaded += (_, _) => SearchBox.Focus();
    }

    public string ResultTable { get; private set; } = "/";
    public string ResultSymbol { get; private set; } = ">";

    private void RefreshList()
    {
        var term = SearchBox?.Text?.Trim() ?? "";
        var category = (CategoryBox?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "全部";
        var list = _all.Where(o =>
            (category == "全部" || o.Category == category) &&
            (term.Length == 0 || o.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             o.Symbol.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             o.Category.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        SymbolList.ItemsSource = list;
        if (_selected is not null && list.Contains(_selected)) SymbolList.SelectedItem = _selected;
    }

    private void UpdateCurrent()
    {
        if (_selected is null) return;
        ResultTable = _selected.Table;
        ResultSymbol = _selected.Symbol;
        CurrentText.Text = $"当前：{_selected.Table}{_selected.Symbol}  ·  {_selected.Name}";
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshList();

    private void Category_Changed(object sender, SelectionChangedEventArgs e) => RefreshList();

    private void SymbolList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SymbolList.SelectedItem is SymbolOption option)
        {
            _selected = option;
            UpdateCurrent();
        }
    }

    private void SymbolList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => Select_Click(sender, e);

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is null) return;
        ResultTable = _selected.Table;
        ResultSymbol = _selected.Symbol;
        DialogResult = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }
}
