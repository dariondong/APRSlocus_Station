using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using APRSlocusStation.ViewModels;

namespace APRSlocusStation.Views;

public partial class MessagesPage : UserControl
{
    private MainViewModel? _vm;

    public MessagesPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _vm = DataContext as MainViewModel;
        if (_vm is null) return;
        _vm.ChatMessages.CollectionChanged += OnChatChanged;
        _vm.ScrollToEndRequested += ScrollToEnd;
        ScrollToEnd();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        _vm.ChatMessages.CollectionChanged -= OnChatChanged;
        _vm.ScrollToEndRequested -= ScrollToEnd;
    }

    private void OnChatChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScrollToEnd();

    private void ScrollToEnd()
    {
        if (ChatList.Items.Count == 0) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                var last = ChatList.Items[^1];
                ChatList.ScrollIntoView(last);
            }
            catch { }
        }), DispatcherPriority.Background);
    }

    private void Compose_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            if (_vm?.SendMessageCommand.CanExecute(null) == true)
                _vm.SendMessageCommand.Execute(null);
        }
    }

    private void NewChat_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _vm?.StartChatCommand.Execute(null);
        }
    }
}
