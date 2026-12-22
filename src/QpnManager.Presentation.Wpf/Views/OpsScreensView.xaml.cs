using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using QpnManager.Application.Scanning;
using QpnManager.Presentation.Wpf.ViewModels;

namespace QpnManager.Presentation.Wpf.Views;

public partial class OpsScreensView : UserControl
{
    public OpsScreensView()
    {
        InitializeComponent();
        UpdateApiStatus();
    }

    private void UpdateApiStatus()
    {
        ApiPassword.Clear();
        var api = WorkspaceApi.Load();
        ApiInfo.Text = api == null ? "Chưa lưu khóa. OCR và tìm kiếm ngoại tuyến vẫn hoạt động." :
            "Đã mã hóa theo tài khoản Windows. Để trống khóa để chỉ đổi model. Chỉ dùng API khi bạn chọn trực tuyến.";
        if (api == null) return;
        ApiUrl.Text = api.Url;
        ApiModel.Text = api.Model;
    }

    private void SaveApi(object sender, RoutedEventArgs e)
    {
        try
        {
            var old = WorkspaceApi.Load();
            var url = ApiUrl.Text.Trim().TrimEnd('/');
            var key = ApiPassword.Password.Trim();
            if (key.Length == 0 && old?.Url == url) key = old.Key;
            new WorkspaceApi { Url = url, Key = key, Model = ApiModel.Text.Trim() }.Save();
            UpdateApiStatus();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Cài đặt API"); }
    }

    private void ClearApi(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Xóa khóa dùng chung trên tài khoản Windows này?", "API key",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try { WorkspaceApi.Clear(); UpdateApiStatus(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Cài đặt API"); }
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.LoadAsync();
        }
    }

    private async void OnExportExcelReport(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Lưu báo cáo chất lượng QPN",
            Filter = "Excel Workbook (*.xlsx)|*.xlsx",
            FileName = $"QPN-Report-{DateTime.Now:yyyyMMdd-HHmm}.xlsx",
        };

        if (dialog.ShowDialog() == true)
        {
            await Vm.ExportExcelReportAsync(dialog.FileName);
        }
    }

    private async void OnAddWatchFolder(object sender, RoutedEventArgs e)
    {
        if (Vm is null)
        {
            return;
        }

        var picker = new OpenFolderDialog { Title = "Chọn thư mục tài liệu để giám sát", Multiselect = false };
        if (picker.ShowDialog() == true)
        {
            await Vm.AddWatchFolderAsync(picker.FolderName, "General", recursive: true);
        }
    }

    private async void OnScanAllFolders(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.ScanAllWatchFoldersAsync();
        }
    }

    private void OnToggleLiveWatch(object sender, RoutedEventArgs e) => Vm?.ToggleLiveWatching();

    private async void OnToggleFolderEnabled(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && WatchFoldersGrid.SelectedItem is WatchFolder folder)
        {
            await Vm.ToggleWatchFolderAsync(folder);
        }
    }

    private async void OnRemoveFolder(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && WatchFoldersGrid.SelectedItem is WatchFolder folder)
        {
            await Vm.RemoveWatchFolderAsync(folder);
        }
    }

    private async void OnBackupNow(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Vm is not null)
            {
                await Vm.RunBackupNowAsync();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Sao lưu thất bại: {ex.Message}", "Cài đặt", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OnRunHealthCheck(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Vm is not null)
            {
                await Vm.RunHealthCheckAsync();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Kiểm tra thất bại: {ex.Message}", "Cài đặt", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OnSelectQpnFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Vm is null)
            {
                return;
            }

            var picker = new OpenFolderDialog { Title = "Chọn thư mục tài liệu QPN", Multiselect = false };
            if (picker.ShowDialog() == true)
            {
                await Vm.SetQpnFolderAsync(picker.FolderName);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không cấu hình được thư mục QPN: {ex.Message}", "Cài đặt", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OnSelectCountermeasureFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Vm is null)
            {
                return;
            }

            var picker = new OpenFolderDialog { Title = "Chọn thư mục tài liệu Đối sách", Multiselect = false };
            if (picker.ShowDialog() == true)
            {
                await Vm.SetCountermeasureFolderAsync(picker.FolderName);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không cấu hình được thư mục Đối sách: {ex.Message}", "Cài đặt", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnOpenQpnFolder(object sender, RoutedEventArgs e) => Vm?.OpenInShell(Vm.QpnFolderPath);

    private void OnOpenCountermeasureFolder(object sender, RoutedEventArgs e) => Vm?.OpenInShell(Vm.CountermeasureFolderPath);

    private async void OnScanConfiguredFolders(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Vm is not null)
            {
                await Vm.ScanConfiguredFoldersAsync();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Quét thư mục thất bại: {ex.Message}", "Cài đặt", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
