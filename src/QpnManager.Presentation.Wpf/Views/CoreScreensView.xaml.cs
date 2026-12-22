using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using QpnManager.Application.Matching;
using QpnManager.Application.Workspace;
using QpnManager.Infrastructure.Search;
using QpnManager.Presentation.Wpf.ViewModels;

namespace QpnManager.Presentation.Wpf.Views;

public partial class CoreScreensView : UserControl
{
    public CoreScreensView()
    {
        InitializeComponent();
    }

    public event EventHandler? ImportPasteRequested;
    public event EventHandler? ImportExcelRequested;
    public event EventHandler? ScanFolderRequested;

    private MainViewModel? Vm => DataContext as MainViewModel;

    private void OnRequestImportPaste(object sender, RoutedEventArgs e) => ImportPasteRequested?.Invoke(this, EventArgs.Empty);
    private void OnRequestImportExcel(object sender, RoutedEventArgs e) => ImportExcelRequested?.Invoke(this, EventArgs.Empty);
    private void OnRequestScanFolder(object sender, RoutedEventArgs e) => ScanFolderRequested?.Invoke(this, EventArgs.Empty);

    private async void OnScanConfiguredFolders(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Vm is null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(Vm.QpnFolderPath) && string.IsNullOrWhiteSpace(Vm.CountermeasureFolderPath))
            {
                MessageBox.Show(
                    "Chưa cấu hình thư mục QPN hoặc Đối sách. Chuyển sang mục Cài đặt để chọn thư mục.",
                    "Quét thư mục",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Vm.NavigateTo(ScreenKey.Settings);
                return;
            }

            await Vm.ScanConfiguredFoldersAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Quét thư mục thất bại: {ex.Message}", "Quét thư mục", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void OnRefresh(object sender, RoutedEventArgs e)
    {
        try
        {
            if (Vm is not null)
            {
                await Vm.LoadAsync();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Làm mới thất bại: {ex.Message}", "Làm mới", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnOpenSelectedQpnFile(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && QpnFilesGrid.SelectedItem is FileRowViewModel file)
        {
            Vm.OpenInShell(file.Path);
        }
    }

    private void OnRevealSelectedQpnFile(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && QpnFilesGrid.SelectedItem is FileRowViewModel file)
        {
            Vm.OpenInShell(file.Path, revealInFolder: true);
        }
    }

    private void OnOpenQpnFileRow(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not null && QpnFilesGrid.SelectedItem is FileRowViewModel file)
        {
            Vm.OpenInShell(file.Path);
        }
    }

    private void OnOpenSelectedCmFile(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && CmFilesGrid.SelectedItem is FileRowViewModel file)
        {
            Vm.OpenInShell(file.Path);
        }
    }

    private void OnRevealSelectedCmFile(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && CmFilesGrid.SelectedItem is FileRowViewModel file)
        {
            Vm.OpenInShell(file.Path, revealInFolder: true);
        }
    }

    private void OnOpenCmFileRow(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not null && CmFilesGrid.SelectedItem is FileRowViewModel file)
        {
            Vm.OpenInShell(file.Path);
        }
    }

    private void OpenRecord(object sender, MouseButtonEventArgs e)
    {
        if (Vm?.SelectedRecord != null) Vm.NavigateTo(ScreenKey.QpnManager);
    }

    private async void OnBatchFinal(object sender, RoutedEventArgs e)
    {
        if (Vm is not { CanStartOperation: true } vm) return;
        if (vm.SelectedRecord is { } row &&
            System.Text.Json.JsonSerializer.Serialize(vm.DetailEditor) !=
            System.Text.Json.JsonSerializer.Serialize(QpnDetailEditorViewModel.FromRow(row)))
        {
            MessageBox.Show("Hồ sơ đang có thay đổi chưa lưu. Hãy lưu hoặc tải lại hồ sơ trước khi trích hàng loạt.");
            return;
        }
        var dialog = new FinalBatchDialog(vm.FinalReports) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        await vm.LoadAsync();
        vm.StatusText = dialog.Summary;
    }

    private async void OnExtractFinal(object sender, RoutedEventArgs e)
    {
        if (Vm is not { SelectedRecord: { } record } vm) return;
        var draft = vm.DetailEditor;
        var files = vm.SelectedRecordLinks.Where(x => x.QpnId == record.Id &&
            x.FilePath.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)).ToList();
        bool IsFinal(LinkedDocumentItem file) => FinalReportExtractor.IsFinal(file.FileName) ||
            FinalReportExtractor.IsFinal(vm.DocumentVersions.Where(v => v.FileIndexId == file.FileIndexId)
                .OrderByDescending(v => v.Id).FirstOrDefault()?.VersionLabel ?? "");
        var finals = files.Where(IsFinal).ToList();
        var source = SelectedLinksList.SelectedItem as LinkedDocumentItem;
        if (source == null && finals.Count == 1) source = finals[0];
        if (source == null || !files.Contains(source))
        {
            MessageBox.Show(files.Count == 0 ? "Hồ sơ chưa liên kết PPTX." :
                "Chọn đúng tệp PPTX bản Final trong danh sách liên kết rồi trích lại.", "Trích bản Final");
            return;
        }
        if (!IsFinal(source) && MessageBox.Show($"Tệp chưa có nhãn Final. Dùng {source.FileName} làm bản Final cho lần trích này?",
            record.Code, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        var button = (Button)sender;
        button.SetCurrentValue(IsEnabledProperty, false);
        var label = button.Content;
        button.Content = "Đang đọc slide và nhận dạng chữ trong ảnh…";
        try
        {
            var result = await Task.Run(() => FinalReportExtractor.Read(source.FilePath));
            var ocrInfo = result.OcrImages + result.UnreadableImages == 0 ? "" :
                $"\nOCR tiếng Việt · Đọc được {result.OcrImages} ảnh, không đọc được {result.UnreadableImages} ảnh. Kiểm tra lại chữ và số." +
                (result.OcrError == null ? "" : $"\n{result.OcrError}");
            if (vm.SelectedRecord?.Id != source.QpnId || vm.DetailEditor != draft || !vm.SelectedRecordLinks.Contains(source)) return;
            if (result.Cause.Length == 0 && result.Improvement.Length == 0)
            {
                MessageBox.Show("Không tìm thấy nội dung dưới tiêu đề Nguyên nhân hoặc Nội dung cải tiến. Kiểm tra tiêu đề và độ rõ của ảnh." + ocrInfo, source.FileName);
                return;
            }
            static string Preview(string text, string slides) => text.Length == 0 ? "Giữ nguyên dữ liệu hiện có" :
                $"Slide {slides}\n" + (text.Length > 280 ? text[..280] + "…" : text);
            var message = $"{source.FileName}{ocrInfo}\n\nNguyên nhân · {Preview(result.Cause, result.CauseSlides)}" +
                $"\n\nNội dung cải tiến · {Preview(result.Improvement, result.ImprovementSlides)}" +
                "\n\nThay nội dung các ô tìm được trong bản nháp? Bấm Lưu thay đổi để ghi vào hồ sơ.";
            if (MessageBox.Show(Window.GetWindow(this), message, $"Trích bản Final · {record.Code}",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (vm.DetailEditor != draft || vm.SelectedRecord?.Id != record.Id) return;
            if (result.Cause.Length > 0) CauseBox.SetCurrentValue(TextBox.TextProperty, result.Cause);
            if (result.Improvement.Length > 0) ImprovementBox.SetCurrentValue(TextBox.TextProperty, result.Improvement);
            CauseBox.BringIntoView();
            vm.StatusText = $"Đã trích từ {source.FileName} · Kiểm tra nội dung và bấm Lưu thay đổi.";
        }
        catch (Exception ex) { MessageBox.Show($"Không thể trích {source.FileName}. {ex.Message}", "Trích bản Final"); }
        finally
        {
            button.Content = label;
            button.GetBindingExpression(IsEnabledProperty)?.UpdateTarget();
        }
    }

    private async void OnEditPresentation(object sender, RoutedEventArgs e)
    {
        if (Vm is not { SelectedRecord: { } record } vm) return;
        var files = vm.SelectedRecordLinks.Where(x => x.QpnId == record.Id &&
            x.FilePath.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase)).ToList();
        var source = SelectedLinksList.SelectedItem as LinkedDocumentItem;
        if (source == null && files.Count == 1) source = files[0];
        if (source == null || !files.Contains(source))
        {
            MessageBox.Show(files.Count == 0 ? "Hồ sơ chưa liên kết tệp PPTX." : "Chọn một tệp PPTX trong danh sách liên kết rồi bấm Sửa PPTX.");
            return;
        }
        if (Window.GetWindow(this) is MainWindow main && await main.EditAsync(source) is string saved)
        {
            try
            {
                await vm.RefreshEditedLinksAsync(source);
                SelectedLinksList.SelectedItem = vm.SelectedRecordLinks.FirstOrDefault(x => x.FileName == saved);
                vm.StatusText = $"Đã lưu bản sửa vào hồ sơ {source.QpnCode} · {saved}";
            }
            catch (Exception ex) { vm.StatusText = $"Đã lưu, cần tải lại danh sách. {ex.Message}"; }
        }
    }

    private void OnOpenSelectedLink(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not null && SelectedLinksList.SelectedItem is LinkedDocumentItem link)
        {
            Vm.OpenInShell(link.FilePath);
        }
    }

    private void OnOpenSelectedCmLink(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && CmLinksGrid.SelectedItem is LinkedDocumentItem link)
        {
            Vm.OpenInShell(link.FilePath);
        }
    }

    private void OnOpenLinkedRow(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not null && sender is DataGrid { SelectedItem: LinkedDocumentItem link })
        {
            Vm.OpenInShell(link.FilePath);
        }
    }

    private async void OnRunAutoMatch(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.RunAutoMatchingAsync();
        }
    }

    private async void OnUndoSelectedBatch(object sender, RoutedEventArgs e)
    {
        if (Vm is null || BatchesGrid.SelectedItem is not ImportBatchRecord batch)
        {
            MessageBox.Show("Hãy chọn một lô nhập trong bảng để hoàn tác.", "Hoàn tác", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        await Vm.UndoImportBatchAsync(batch.Id);
    }

    private async void OnSaveDetails(object sender, RoutedEventArgs e)
    {
        if (Vm is not null)
        {
            await Vm.SaveSelectedRecordDetailsAsync();
        }
    }

    private void OnOpenLinkedFile(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && sender is FrameworkElement { Tag: string path })
        {
            Vm.OpenInShell(path);
        }
    }

    private async void OnLinkCountermeasure(object sender, RoutedEventArgs e)
    {
        if (Vm is null || CmQpnCombo.SelectedItem is not QpnRowViewModel qpn || CmFileCombo.SelectedItem is not FileRowViewModel file)
        {
            MessageBox.Show("Chọn cả mã QPN và tệp đối sách.", "Gắn đối sách", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        await Vm.AddManualLinkAsync(qpn.Id, file.Id, "Countermeasure");
    }

    private async void OnManualLink(object sender, RoutedEventArgs e)
    {
        if (Vm is null || ManualQpnCombo.SelectedItem is not QpnRowViewModel qpn || ManualFileCombo.SelectedItem is not FileRowViewModel file)
        {
            MessageBox.Show("Chọn mã QPN và tệp để ghép.", "Ghép thủ công", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var linkType = ManualTypeCombo.SelectedItem as string ?? "Qpn";
        await Vm.AddManualLinkAsync(qpn.Id, file.Id, linkType);
    }

    private async void OnConfirmCandidate(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && CandidatesGrid.SelectedItem is MatchingCandidate c)
        {
            await Vm.ConfirmCandidateAsync(c);
        }
    }

    private async void OnRejectCandidate(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && CandidatesGrid.SelectedItem is MatchingCandidate c)
        {
            await Vm.RejectCandidateAsync(c);
        }
    }

    private async void OnUnlinkSelected(object sender, RoutedEventArgs e)
    {
        if (Vm is not null && LinksGrid.SelectedItem is LinkedDocumentItem link)
        {
            await Vm.RemoveLinkAsync(link);
        }
    }
}
