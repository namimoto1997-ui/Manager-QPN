using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using QpnManager.Presentation.Wpf.ViewModels;

namespace QpnManager.Presentation.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private bool _isDarkMode;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.LoadAsync();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private async void OnRefresh(object sender, RoutedEventArgs e) => await _viewModel.LoadAsync();

    private async void OnImportQpn(object sender, RoutedEventArgs e)
    {
        var importViewModel = _viewModel.CreateImportViewModel();
        var dialog = new ImportQpnDialog(importViewModel) { Owner = this };

        if (dialog.ShowDialog() != true || importViewModel.Result is null)
        {
            return;
        }

        await _viewModel.LoadAsync();
        _viewModel.StatusText =
            $"Đã nhập {importViewModel.Result.Inserted:N0} QPN · "
            + $"bỏ qua {importViewModel.Result.Skipped:N0} · "
            + $"{importViewModel.Result.Invalid:N0} không hợp lệ";
    }

    private async void OnImportFromFile(object sender, RoutedEventArgs e)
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

    private async void OnScanFolder(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog
        {
            Title = "Chọn thư mục tài liệu QPN để quét",
            Multiselect = false,
        };

        if (picker.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var summary = await _viewModel.ScanFolderAsync(picker.FolderName);
            var message = summary.RootMissing
                ? "Thư mục không còn tồn tại. Hãy chọn lại một thư mục đang truy cập được."
                : $"Đã kiểm tra {summary.Discovered:N0} tệp.\n"
                    + $"Thêm mới: {summary.Added:N0}\n"
                    + $"Cập nhật: {summary.Updated:N0}\n"
                    + $"Đổi tên: {summary.Renamed:N0}\n"
                    + $"Không khả dụng: {summary.MarkedUnavailable:N0}\n"
                    + $"Tạm bỏ qua: {summary.TemporarySkipped + summary.Unstable + summary.Locked:N0}\n"
                    + $"Thời gian: {summary.Duration.TotalSeconds:0.0} giây";

            MessageBox.Show(
                this,
                message,
                summary.RootMissing ? "Không thể quét thư mục" : "Quét thư mục hoàn tất",
                MessageBoxButton.OK,
                summary.RootMissing ? MessageBoxImage.Warning : MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            _viewModel.StatusText = "Quét thư mục thất bại. Chọn thư mục khác rồi thử lại.";
            MessageBox.Show(
                this,
                $"Không thể quét thư mục. Tài liệu nguồn không bị thay đổi.\n\nChi tiết: {ex.Message}",
                "Lỗi quét thư mục",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OnToggleTheme(object sender, RoutedEventArgs e)
    {
        _isDarkMode = !_isDarkMode;
        ThemeManager.Apply(_isDarkMode);

        ThemeToggleButton.Content = _isDarkMode ? "\uE793" : "\uE706";
        ThemeToggleButton.ToolTip = _isDarkMode
            ? "Chuyển sang giao diện sáng"
            : "Chuyển sang giao diện tối";
        _viewModel.StatusText = _isDarkMode
            ? "Đã bật giao diện tối"
            : "Đã bật giao diện sáng";
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }
}
