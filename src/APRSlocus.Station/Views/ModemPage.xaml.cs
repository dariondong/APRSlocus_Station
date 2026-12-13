using System.Windows;
using System.Windows.Controls;
using APRSlocusStation.Services;
using APRSlocusStation.ViewModels;

namespace APRSlocusStation.Views;

public partial class ModemPage : UserControl
{
    private MainViewModel? _vm;

    public ModemPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _vm = DataContext as MainViewModel;
        if (_vm is null) return;
        Spectrum.IsLight = _vm.Settings.Theme == "light";
        _vm.SpectrumArrived -= OnSpectrum;
        _vm.SpectrumArrived += OnSpectrum;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        _vm.SpectrumArrived -= OnSpectrum;
    }

    private void OnSpectrum(SpectrumEventArgs e)
    {
        Spectrum.Push(e.Db, e.Level);
    }
}
