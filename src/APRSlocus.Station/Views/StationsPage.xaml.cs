using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using APRSlocusStation.ViewModels;

namespace APRSlocusStation.Views;

public partial class StationsPage : UserControl
{
    public StationsPage()
    {
        InitializeComponent();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm?.SelectedStation is null) return;
        Vm.SelectStationByCall(Vm.SelectedStation.Call);
    }

    private void ShowOnMap_Click(object sender, RoutedEventArgs e)
    {
        if (Vm?.SelectedStation is null) return;
        Vm.SelectStationByCall(Vm.SelectedStation.Call);
    }

    private void Message_Click(object sender, RoutedEventArgs e)
    {
        if (Vm?.SelectedStation is null) return;
        Vm.OpenChatWith(Vm.SelectedStation.Call);
    }

    private void CloseDetail_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not null) Vm.SelectedStation = null;
    }
}
