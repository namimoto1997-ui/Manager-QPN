using System.ComponentModel;
using System.Windows;
using QpnManager.Presentation.Wpf.ViewModels;

namespace QpnManager.Presentation.Wpf;

public partial class ImportQpnDialog : Window
{
    private readonly ImportQpnViewModel _viewModel;

    public ImportQpnDialog(ImportQpnViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += (_, _) => InputTextBox.Focus();
        Closing += OnClosing;
    }

    private async void OnPreview(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.PreviewAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Lỗi xem trước: {ex.Message}", "Nhập QPN", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OnCommit(object sender, RoutedEventArgs e)
    {
        try
        {
            if (await _viewModel.CommitAsync())
            {
                DialogResult = true;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Lỗi nhập dữ liệu: {ex.Message}", "Nhập QPN", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_viewModel.IsBusy)
        {
            e.Cancel = true;
        }
    }
}
