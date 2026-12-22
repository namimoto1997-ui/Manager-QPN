using System.Windows;
using Microsoft.Win32;
using QpnManager.Presentation.Wpf.ViewModels;

namespace QpnManager.Presentation.Wpf;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private bool _isDarkMode;

    private PresentationEditor? _editor;

    private ScreenKey _returnScreen = ScreenKey.Overview;

    private async void OnScreenChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.SelectedScreen) || _viewModel.SelectedScreen is not { } screen) return;
        if (screen.Key == ScreenKey.Standardize)
        {
            if (_editor != null) return;
            if (_viewModel.CanStartOperation) await EditAsync(null);
            else _ = Dispatcher.InvokeAsync(() => _viewModel.NavigateTo(_returnScreen));
        }
        else if (_editor != null)
        {
            _editor.Back();
            if (!_editor.Completion.IsCompleted)
                _ = Dispatcher.InvokeAsync(() => _viewModel.NavigateTo(ScreenKey.Standardize));
        }
        else _returnScreen = screen.Key;
    }

    internal async Task<string?> EditAsync(QpnManager.Application.Workspace.LinkedDocumentItem? source)
    {
        if (_editor != null) return null;
        using var editor = new PresentationEditor(_viewModel, source);
        _editor = editor;
        _viewModel.NavigateTo(ScreenKey.Standardize);
        ManagerPanel.Visibility = Visibility.Collapsed;
        EditPanel.Content = editor;
        EditPanel.Visibility = Visibility.Visible;
        var saved = await editor.Completion;
        EditPanel.Content = null;
        EditPanel.Visibility = Visibility.Collapsed;
        ManagerPanel.Visibility = Visibility.Visible;
        _editor = null;
        if (_viewModel.SelectedScreen?.Key == ScreenKey.Standardize) _viewModel.NavigateTo(_returnScreen);
        else if (_viewModel.SelectedScreen is { } screen) _returnScreen = screen.Key;
        return saved;
    }

    private void OnQuickSearch(object sender, RoutedEventArgs e)
    {
        _viewModel.SearchText = QuickSearch.Text.Trim();
        _viewModel.NavigateTo(ScreenKey.QpnManager);
    }

    private void OnSearchKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) OnQuickSearch(sender, e);
    }

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _viewModel.PropertyChanged += OnScreenChanged;
        PreviewKeyDown += (_, e) =>
        {
            if (_editor == null && e.Key == System.Windows.Input.Key.K &&
                System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                QuickSearch.Focus();
                QuickSearch.SelectAll();
                e.Handled = true;
            }
        };
        Loaded += OnLoaded;
        Closing += (_, e) => e.Cancel = _editor != null && !_editor.CanLeave();
        Closed += (_, _) =>
        {
            _editor?.Dispose();
            _viewModel.Dispose();
        };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.LoadAsync();
        }
        catch (Exception ex)
        {
            _viewModel.StatusText = $"Lỗi khởi tạo: {ex.Message}";
        }
    }

    private async void OnImportQpnRequested(object? sender, EventArgs e)
    {
        try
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
        catch (Exception ex)
        {
            _viewModel.StatusText = $"Nhập QPN thất bại: {ex.Message}";
        }
    }

    private async void OnImportExcelRequested(object? sender, EventArgs e)
    {
        try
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
        catch (Exception ex)
        {
            _viewModel.StatusText = $"Nhập từ tệp thất bại: {ex.Message}";
        }
    }

    private async void OnScanFolderRequested(object? sender, EventArgs e)
    {
        try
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

            var summary = await _viewModel.ScanFolderAsync(picker.FolderName);
            var message = summary.RootMissing
                ? "Thư mục không còn tồn tại. Hãy chọn lại một thư mục đang truy cập được."
                : $"Đã kiểm tra {summary.Discovered:N0} tệp.\n"
                    + $"Thêm mới: {summary.Added:N0}\n"
                    + $"Cập nhật: {summary.Updated:N0}\n"
                    + $"Đổi tên: {summary.Renamed:N0}\n"
                    + $"Không khả dụng: {summary.MarkedUnavailable:N0}\n"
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
            _viewModel.StatusText = $"Quét thư mục thất bại: {ex.Message}";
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
}
