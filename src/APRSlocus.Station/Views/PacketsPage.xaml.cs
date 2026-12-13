using System.Windows;
using System.Windows.Controls;
using APRSlocusStation.ViewModels;

namespace APRSlocusStation.Views;

public partial class PacketsPage : UserControl
{
    public PacketsPage()
    {
        InitializeComponent();
    }

    private void CopyRaw_Click(object sender, RoutedEventArgs e)
    {
        if ((DataContext as MainViewModel)?.SelectedPacket is not { } p) return;
        try { Clipboard.SetText(p.Raw); } catch { }
    }
}
