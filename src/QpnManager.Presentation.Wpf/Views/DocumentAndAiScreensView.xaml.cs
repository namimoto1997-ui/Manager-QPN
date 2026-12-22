using System.Windows;
using System.Windows.Controls;
using QpnManager.Application.Search;
using QpnManager.Application.Workspace;
using QpnManager.Domain.Qpn;
using QpnManager.Presentation.Wpf.ViewModels;

namespace QpnManager.Presentation.Wpf.Views;

public partial class DocumentAndAiScreensView : UserControl
{
    public DocumentAndAiScreensView()
    {
        InitializeComponent();
        DeadlineDatePicker.SelectedDate = DateTime.Today.AddDays(3);
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private async void OnViewerFileSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Vm is not null && ViewerFilesGrid.SelectedItem is FileRowViewModel file)
        {
            await Vm.PreviewFileAsync(file.Path, exportPdfViaPowerPoint: false);
        }
    }

    private async void OnPreviewText(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && ViewerFilesGrid.SelectedItem is FileRowViewModel file)
        {
            await Vm.PreviewFileAsync(file.Path, exportPdfViaPowerPoint: false);
        }
    }

    private async void OnPreviewPdf(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && ViewerFilesGrid.SelectedItem is FileRowViewModel file)
        {
            await Vm.PreviewFileAsync(file.Path, exportPdfViaPowerPoint: true);
        }
    }

    private void OnOpenGeneratedPdf(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && !string.IsNullOrEmpty(Vm.ViewerGeneratedPdfPath))
        {
            Vm.OpenInShell(Vm.ViewerGeneratedPdfPath);
        }
    }

    private void OnOpenOriginal(object sender, RoutedEventArgs e) => Vm?.OpenInShell(Vm.ViewerSelectedPath);
    private void OnRevealFolder(object sender, RoutedEventArgs e) => Vm?.OpenInShell(Vm.ViewerSelectedPath, revealInFolder: true);
    private void OnCopyPath(object sender, RoutedEventArgs e) => Vm?.CopyPathToClipboard(Vm.ViewerSelectedPath);

    private async void OnRunGlobalSearch(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.RunGlobalSearchAsync();
        }
    }

    private async void OnIndexFts(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.IndexFtsAsync();
        }
    }

    private void OnOpenSearchHit(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && SearchHitsGrid.SelectedItem is SearchHit hit && !string.IsNullOrEmpty(hit.FilePath))
        {
            Vm.OpenInShell(hit.FilePath);
        }
    }

    private async void OnAddDeadline(object sender, RoutedEventArgs e)
    {
        if (Vm is null || DeadlineQpnCombo.SelectedItem is not QpnRowViewModel qpn || DeadlineDatePicker.SelectedDate is not { } due)
        {
            MessageBox.Show("Chọn mã QPN và ngày hạn xử lý.", "Thêm Deadline", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var stage = DeadlineStageCombo.SelectedItem is DeadlineStage s ? s : DeadlineStage.CorrectiveAction;
        await Vm.AddDeadlineAsync(qpn.Id, DeadlineKindBox.Text == "Đối sách" ? "Countermeasure" : DeadlineKindBox.Text, due, stage);
    }

    private async void OnAdvanceDeadline(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && DeadlinesGrid.SelectedItem is DeadlineItem item)
        {
            await Vm.AdvanceDeadlineAsync(item);
        }
    }

    private async void OnDeleteDeadline(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && DeadlinesGrid.SelectedItem is DeadlineItem item)
        {
            await Vm.DeleteDeadlineAsync(item);
        }
    }

    private async void OnSyncVersions(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.SyncVersionsAsync();
        }
    }

    private async void OnSetVersionLabel(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && VersionsGrid.SelectedItem is DocumentVersionItem item)
        {
            await Vm.UpdateVersionLabelAsync(item, VersionLabelBox.Text);
        }
    }

    private async void OnAskApi(object sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || string.IsNullOrWhiteSpace(vm.AssistantQuery)) return;
        var api = WorkspaceApi.Load();
        if (api == null) { MessageBox.Show("Hãy lưu API key trong Cài đặt."); return; }
        if (MessageBox.Show($"Gửi riêng câu hỏi bạn nhập đến {api.Url}? Không nhập tài liệu nội bộ.", "Hỏi qua API",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            await vm.AskApiAsync(api);
    }

    private async void OnAskAssistant(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.AskLocalAssistantAsync();
        }
    }

    private void OnOpenCitationFile(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && CitationsGrid.SelectedItem is AssistantCitation c && !string.IsNullOrEmpty(c.FilePath))
        {
            Vm.OpenInShell(c.FilePath);
        }
    }
}

public sealed class DeadlineLabelConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => value switch
        {
            "Countermeasure" => "Đối sách",
            DeadlineStage.Received => "Tiếp nhận",
            DeadlineStage.Containment => "Ngăn chặn",
            DeadlineStage.RootCause => "Nguyên nhân gốc",
            DeadlineStage.CorrectiveAction => "Khắc phục",
            DeadlineStage.Verification => "Xác minh",
            DeadlineStage.Closed => "Đã đóng",
            _ => value
        };

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
