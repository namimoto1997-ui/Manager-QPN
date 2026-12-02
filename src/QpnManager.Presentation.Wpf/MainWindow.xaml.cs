using System.Windows;
using QpnManager.Presentation.Wpf.ViewModels;

namespace QpnManager.Presentation.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.LoadAsync();
    }

    private async void OnRefresh(object sender, RoutedEventArgs e) => await _viewModel.LoadAsync();
}
