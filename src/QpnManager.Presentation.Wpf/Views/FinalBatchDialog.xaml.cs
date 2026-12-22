using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using QpnManager.Infrastructure.Workspace;

namespace QpnManager.Presentation.Wpf.Views;

public partial class FinalBatchDialog : Window
{
    private sealed class Row(FinalResult result, bool replace)
    {
        public FinalResult Result => result;
        public string? Cause => result.Cause(replace);
        public string? Improvement => result.Improvement(replace);
        public bool CanSave => result.Changed(replace);
        public bool Include { get; set; } = result.Changed(replace);
        public string State => result.Error ?? (!CanSave ? "Giữ nguyên" :
            result.Text!.UnreadableImages > 0 ? "Kiểm tra ảnh" :
            result.Text.Cause.Length == 0 ? "Thiếu nguyên nhân" :
            result.Text.Improvement.Length == 0 ? "Thiếu cải tiến" :
            result.Text.OcrImages > 0 ? "Đã đọc bằng OCR" : "Đã đọc văn bản");
    }

    private readonly FinalBatch _batch;
    private readonly CancellationTokenSource _stop = new();
    private List<FinalResult> _results = [];
    private List<Row> _rows = [];
    private bool _scanning = true, _saving;
    public string Summary { get; private set; } = "";

    public FinalBatchDialog(FinalBatch batch)
    {
        _batch = batch;
        InitializeComponent();
    }

    private async void Scan(object sender, RoutedEventArgs e)
    {
        Loaded -= Scan;
        var progress = new Progress<(int Done, int Total, string Code)>(p =>
        {
            if (!_scanning || _stop.IsCancellationRequested) return;
            ProgressBar.IsIndeterminate = false;
            ProgressBar.Maximum = p.Total;
            ProgressBar.Value = p.Done;
            Status.Text = $"Đang đọc {p.Code} · {p.Done + 1}/{p.Total}";
        });
        try
        {
            _results = await Task.Run(() => _batch.PreviewAsync(progress, _stop.Token));
            _stop.Token.ThrowIfCancellationRequested();
            Overwrite.IsEnabled = _results.Count > 0;
            Rebuild(this, e);
        }
        catch (OperationCanceledException) { Status.Text = "Đã dừng. Chưa lưu hồ sơ nào."; }
        catch (Exception ex) { Status.Text = $"Không quét được · {ex.Message}"; }
        finally
        {
            _scanning = false;
            ProgressBar.Visibility = Visibility.Hidden;
            CancelButton.Content = "Đóng";
            if (_stop.IsCancellationRequested) Close();
            _stop.Dispose();
        }
    }

    private void Rebuild(object sender, RoutedEventArgs e)
    {
        var excluded = _rows.Where(r => r.CanSave && !r.Include).Select(r => r.Result.Source.Id).ToHashSet();
        _rows = _results.Select(r => new Row(r, Overwrite.IsChecked == true)).ToList();
        foreach (var row in _rows.Where(r => excluded.Contains(r.Result.Source.Id))) row.Include = false;
        Results.ItemsSource = _rows;
        Results.SelectedIndex = _rows.Count > 0 ? 0 : -1;
        RefreshCount(this, e);
    }

    private void RefreshCount(object sender, RoutedEventArgs e)
    {
        int count = _rows.Count(x => x.Include);
        SaveButton.IsEnabled = count > 0;
        SaveButton.Content = $"Lưu {count} hồ sơ";
        Status.Text = _rows.Count == 0 ? "Chưa có PPTX liên kết mang tên hoặc nhãn Final." :
            $"{_rows.Count} hồ sơ có Final   ·   {count} đã chọn   ·   {_rows.Count(x => x.Result.Error != null)} lỗi hoặc cần chọn tệp   ·   " +
            (Overwrite.IsChecked == true ? "Cho phép ghi đè" : "Chỉ điền ô trống");
    }

    private void ShowDetail(object sender, SelectionChangedEventArgs e)
    {
        if (Results.SelectedItem is not Row row) return;
        var r = row.Result;
        FileInfo.Text = $"{r.Source.Code}   ·   {r.FileName}   ·   {row.State}";
        FileInfo.ToolTip = r.Source.Path;
        Detail.Text = r.Error ?? $"Nguyên nhân (slide {(r.Text!.CauseSlides.Length == 0 ? "—" : r.Text.CauseSlides)})   {r.Text.Cause}\n" +
            $"Cải tiến (slide {(r.Text.ImprovementSlides.Length == 0 ? "—" : r.Text.ImprovementSlides)})   {r.Text.Improvement}\n" +
            $"Hiện có   ·   Nguyên nhân: {r.Source.Cause ?? "—"}   ·   Cải tiến: {r.Source.Improvement ?? "—"}";
        Detail.ScrollToHome();
    }

    private async void Save(object sender, RoutedEventArgs e)
    {
        var selected = _rows.Where(r => r.Include && r.CanSave).Select(r => r.Result).ToArray();
        bool replace = Overwrite.IsChecked == true;
        if (replace && MessageBox.Show(this, $"Ghi đè các ô có kết quả mới trong {selected.Length} hồ sơ?",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        _saving = true;
        IsEnabled = false;
        Status.Text = "Đang kiểm tra lại tệp và lưu hồ sơ…";
        try
        {
            var saved = await Task.Run(() => _batch.SaveAsync(selected, replace));
            Summary = $"Đã lưu {saved}/{selected.Length} hồ sơ đã chọn từ bản Final.";
            if (saved < selected.Length)
                MessageBox.Show(this, Summary + " Tệp, liên kết hoặc hồ sơ đã thay đổi. Quét lại để kiểm tra.", Title);
            _saving = false;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Status.Text = $"Chưa lưu · {ex.Message}";
            IsEnabled = true;
            _saving = false;
        }
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();
    private void BeforeClose(object? sender, CancelEventArgs e)
    {
        e.Cancel = _saving || _scanning;
        if (!_scanning) return;
        Status.Text = "Đang dừng sau ảnh hiện tại…";
        _stop.Cancel();
    }
}
