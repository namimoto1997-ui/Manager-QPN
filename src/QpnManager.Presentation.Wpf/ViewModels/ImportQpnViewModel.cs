using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using QpnManager.Application.Import;

namespace QpnManager.Presentation.Wpf.ViewModels;

public sealed class ImportQpnViewModel : INotifyPropertyChanged
{
    private readonly QpnImportService _importService;
    private readonly Func<CancellationToken, Task> _ensureReadyAsync;
    private QpnImportPreview? _preview;
    private string _inputText = string.Empty;
    private string _summaryText = "Dán mỗi mã QPN trên một dòng rồi chọn Xem trước.";
    private string? _errorMessage;
    private bool _isBusy;

    public ImportQpnViewModel(
        QpnImportService importService,
        Func<CancellationToken, Task> ensureReadyAsync)
    {
        _importService = importService ?? throw new ArgumentNullException(nameof(importService));
        _ensureReadyAsync = ensureReadyAsync ?? throw new ArgumentNullException(nameof(ensureReadyAsync));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<ImportPreviewRowViewModel> Rows { get; } = [];

    public QpnImportResult? Result { get; private set; }

    public string InputText
    {
        get => _inputText;
        set
        {
            if (!Set(ref _inputText, value))
            {
                return;
            }

            InvalidatePreview();
            OnPropertyChanged(nameof(CanPreview));
        }
    }

    public string SummaryText
    {
        get => _summaryText;
        private set => Set(ref _summaryText, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (Set(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                NotifyActionStateChanged();
            }
        }
    }

    public bool CanPreview => !IsBusy && !string.IsNullOrWhiteSpace(InputText);

    public bool CanCommit => !IsBusy && _preview?.HasNewCodes == true;

    public bool CanClose => !IsBusy;

    public async Task PreviewAsync(CancellationToken ct = default)
    {
        if (!CanPreview)
        {
            ErrorMessage = "Hãy nhập ít nhất một mã QPN để xem trước.";
            return;
        }

        IsBusy = true;
        ErrorMessage = null;

        try
        {
            await _ensureReadyAsync(ct);
            _preview = await _importService.PreviewPasteAsync(InputText, ct);

            Rows.Clear();
            foreach (var row in _preview.Rows)
            {
                Rows.Add(new ImportPreviewRowViewModel(
                    row.LineNumber,
                    row.Raw,
                    row.Code ?? "—",
                    StatusLabel(row.Status),
                    MessageLabel(row)));
            }

            SummaryText =
                $"{_preview.NewCount:N0} mã mới · "
                + $"{_preview.ExistingCount:N0} đã tồn tại · "
                + $"{_preview.DuplicateInBatchCount:N0} trùng trong danh sách · "
                + $"{_preview.InvalidCount:N0} không hợp lệ";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Không thể kiểm tra danh sách. Giữ nguyên nội dung và thử lại. Chi tiết: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanCommit));
        }
    }

    public async Task<bool> CommitAsync(CancellationToken ct = default)
    {
        if (_preview?.HasNewCodes != true || IsBusy)
        {
            ErrorMessage = "Không có mã QPN mới để nhập. Hãy kiểm tra lại phần xem trước.";
            return false;
        }

        IsBusy = true;
        ErrorMessage = null;

        try
        {
            Result = await _importService.CommitAsync(_preview, ct);
            SummaryText =
                $"Đã nhập {Result.Inserted:N0} QPN · "
                + $"bỏ qua {Result.Skipped:N0} · "
                + $"{Result.Invalid:N0} không hợp lệ";
            return true;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Không thể nhập danh sách. Nội dung vẫn được giữ để bạn thử lại. Chi tiết: {ex.Message}";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void InvalidatePreview()
    {
        _preview = null;
        Result = null;
        Rows.Clear();
        ErrorMessage = null;
        SummaryText = "Nội dung đã thay đổi. Chọn Xem trước để kiểm tra lại.";
        OnPropertyChanged(nameof(CanCommit));
    }

    private void NotifyActionStateChanged()
    {
        OnPropertyChanged(nameof(CanPreview));
        OnPropertyChanged(nameof(CanCommit));
        OnPropertyChanged(nameof(CanClose));
    }

    private static string StatusLabel(QpnImportRowStatus status) => status switch
    {
        QpnImportRowStatus.New => "Mới",
        QpnImportRowStatus.DuplicateInBatch => "Trùng trong danh sách",
        QpnImportRowStatus.AlreadyExists => "Đã tồn tại",
        QpnImportRowStatus.Invalid => "Không hợp lệ",
        _ => "Bỏ qua",
    };

    private static string MessageLabel(QpnImportRow row) => row.Status switch
    {
        QpnImportRowStatus.DuplicateInBatch => "Mã này đã xuất hiện ở dòng trước.",
        QpnImportRowStatus.AlreadyExists => "QPN hiện có được giữ nguyên.",
        QpnImportRowStatus.Invalid => "Không đúng định dạng mã QPN.",
        QpnImportRowStatus.Ignored => "Dòng trống hoặc tiêu đề.",
        _ => row.Message ?? "Sẵn sàng nhập.",
    };

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed record ImportPreviewRowViewModel(
    int LineNumber,
    string Raw,
    string Code,
    string Status,
    string Message);
