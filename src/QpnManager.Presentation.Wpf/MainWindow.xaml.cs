using System.Windows;
using Microsoft.Win32;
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

    private async void OnImport(object sender, RoutedEventArgs e)
    {
        var fileDialog = new OpenFileDialog
        {
            Title = "Chọn file danh sách QPN",
            Filter = "Excel (*.xlsx;*.xls)|*.xlsx;*.xls|Tất cả file (*.*)|*.*",
            CheckFileExists = true,
        };

        if (fileDialog.ShowDialog(this) != true)
        {
            return;
        }

        var importDialog = new ImportDialog(fileDialog.FileName) { Owner = this };
        if (importDialog.ShowDialog() != true || importDialog.SelectedOptions is not { } options)
        {
            return;
        }

        await _viewModel.ImportFromFileAsync(fileDialog.FileName, options);
    }

    private async void OnScan(object sender, RoutedEventArgs e)
    {
        var folderDialog = new OpenFolderDialog { Title = "Chọn thư mục tài liệu" };
        if (folderDialog.ShowDialog(this) != true)
        {
            return;
        }

        await _viewModel.ScanFolderAsync(folderDialog.FolderName);
    }
}
