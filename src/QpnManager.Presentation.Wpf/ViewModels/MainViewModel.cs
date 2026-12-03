using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using QpnManager.Application.Abstractions;
using QpnManager.Application.Import;
using QpnManager.Application.Scanning;
using QpnManager.Domain.Qpn;
using QpnManager.Infrastructure.Files;
using QpnManager.Infrastructure.Import;
using QpnManager.Infrastructure.Scanning;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Presentation.Wpf.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IQpnRepository _repository;
    private readonly QpnImportService _importService;
    private readonly FolderIndexer? _folderIndexer;
    private readonly IFileIndexStore? _fileIndex;
    private readonly ICodeSourceReader _reader = new ExcelCodeSourceReader();
    private bool _schemaReady;
    private bool _isLoading;
    private string _searchText = string.Empty;
    private string _statusText = "Sẵn sàng";
    private NavigationItemViewModel? _selectedScreen;
    private QpnRowViewModel? _selectedRecord;

    public MainViewModel()
        : this(CreateDefaultServices())
    {
    }

    public MainViewModel(IQpnRepository repository)
        : this(repository, new QpnImportService(repository), folderIndexer: null, fileIndex: null)
    {
    }

    private MainViewModel(DefaultServices services)
        : this(services.Repository, services.ImportService, services.FolderIndexer, services.FileIndex)
    {
    }

    private MainViewModel(
        IQpnRepository repository,
        QpnImportService importService,
        FolderIndexer? folderIndexer,
        IFileIndexStore? fileIndex)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _importService = importService ?? throw new ArgumentNullException(nameof(importService));
        _folderIndexer = folderIndexer;
        _fileIndex = fileIndex;
        NavigationItems =
        [
            new("Tổng quan", "\uE80F", "Theo dõi tình trạng QPN và các ưu tiên cần xử lý."),
            new("Danh sách QPN hằng ngày", "\uE8FD", "Nhập và kiểm tra danh sách QPN phát sinh trong ngày."),
            new("Quản lý QPN", "\uE8A5", "Tra cứu hồ sơ, tài liệu và tiến độ xử lý QPN."),
            new("Quản lý đối sách", "\uE73E", "Theo dõi tài liệu đối sách và trạng thái phê duyệt."),
            new("Ghép tài liệu", "\uE71B", "Kiểm tra gợi ý ghép và xác nhận liên kết tài liệu."),
            new("Xem tài liệu", "\uE890", "Xem trước tài liệu cục bộ ở chế độ chỉ đọc."),
            new("Tìm kiếm toàn cục", "\uE721", "Tìm mã QPN, tên tệp và nội dung đã lập chỉ mục."),
            new("Trung tâm deadline", "\uE823", "Theo dõi QPN sắp đến hạn và đã quá hạn."),
            new("Lịch sử phiên bản", "\uE81C", "Xem các phiên bản tài liệu và thay đổi liên quan."),
            new("Trợ lý AI", "\uE99A", "Phân tích dữ liệu cục bộ với nguồn tham chiếu rõ ràng."),
            new("Cơ sở tri thức", "\uE8F1", "Tổ chức bài học và tri thức chất lượng nội bộ."),
            new("Báo cáo", "\uE9D2", "Tổng hợp số liệu và xuất báo cáo chất lượng."),
            new("Nhật ký hoạt động", "\uE9D5", "Theo dõi lịch sử thao tác và thay đổi hệ thống."),
            new("Giám sát thư mục", "\uE8B7", "Quản lý nguồn tài liệu và trạng thái quét thư mục."),
            new("Cài đặt", "\uE713", "Cấu hình ứng dụng, dữ liệu và trải nghiệm làm việc."),
        ];

        _selectedScreen = NavigationItems[0];
        RecordsView = CollectionViewSource.GetDefaultView(Records);
        RecordsView.Filter = MatchesSearch;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }

    public ObservableCollection<QpnRowViewModel> Records { get; } = [];

    public ObservableCollection<FileRowViewModel> Documents { get; } = [];

    public ICollectionView RecordsView { get; }

    public string Title => SelectedScreen?.Label ?? "QPN Manager";

    public string CurrentSectionDescription =>
        SelectedScreen?.Description ?? "Không gian quản lý chất lượng cục bộ.";

    public string VersionText => "v1.0.0-dev · portable";

    public int TotalCount => Records.Count;

    public int CompleteCount => Records.Count(record => record.CompletenessKey == nameof(DocumentCompleteness.Complete));

    public int MissingDocumentCount => Records.Count(record =>
        record.CompletenessKey is nameof(DocumentCompleteness.MissingQpnDocument)
            or nameof(DocumentCompleteness.MissingCountermeasure)
            or nameof(DocumentCompleteness.MissingAll));

    public int OverdueCount => Records.Count(record => record.DeadlineKey == nameof(DeadlineState.Overdue));

    public bool HasRecords => !RecordsView.IsEmpty;

    public bool CanStartOperation => !IsLoading;

    public string FilterSummary => string.IsNullOrWhiteSpace(SearchText)
        ? $"Đang hiển thị {TotalCount} QPN"
        : $"Tìm thấy {RecordsView.Cast<object>().Count()} kết quả";

    public string EmptyStateTitle => string.IsNullOrWhiteSpace(SearchText)
        ? "Chưa có QPN để hiển thị"
        : "Không tìm thấy kết quả";

    public string EmptyStateDescription => string.IsNullOrWhiteSpace(SearchText)
        ? "Nhập danh sách QPN để bắt đầu quản lý hồ sơ và liên kết tài liệu."
        : "Thử mã QPN hoặc từ khóa trạng thái khác.";

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (Set(ref _isLoading, value))
            {
                OnPropertyChanged(nameof(CanStartOperation));
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        set => Set(ref _statusText, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value))
            {
                RecordsView.Refresh();
                if (SelectedRecord is null || !RecordsView.Cast<QpnRowViewModel>().Contains(SelectedRecord))
                {
                    SelectedRecord = RecordsView.Cast<QpnRowViewModel>().FirstOrDefault();
                }

                OnPropertyChanged(nameof(HasRecords));
                OnPropertyChanged(nameof(FilterSummary));
                OnPropertyChanged(nameof(EmptyStateTitle));
                OnPropertyChanged(nameof(EmptyStateDescription));
            }
        }
    }

    public NavigationItemViewModel? SelectedScreen
    {
        get => _selectedScreen;
        set
        {
            if (Set(ref _selectedScreen, value))
            {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(CurrentSectionDescription));
            }
        }
    }

    public QpnRowViewModel? SelectedRecord
    {
        get => _selectedRecord;
        set => Set(ref _selectedRecord, value);
    }

    internal ImportQpnViewModel CreateImportViewModel()
        => new(_importService, EnsureReadyAsync);

    public async Task<ScanSummary> ScanFolderAsync(string rootPath, CancellationToken ct = default)
    {
        if (_folderIndexer is null)
        {
            throw new InvalidOperationException("Folder scanning is not configured for this view model.");
        }

        if (IsLoading)
        {
            throw new InvalidOperationException("Another operation is already running.");
        }

        IsLoading = true;
        StatusText = $"Đang quét {rootPath}…";

        try
        {
            await EnsureReadyAsync(ct);
            var summary = await _folderIndexer.ScanAsync(rootPath, ct: ct);
            StatusText = summary.RootMissing
                ? "Không tìm thấy thư mục đã chọn. Hãy chọn lại một thư mục đang tồn tại."
                : $"Đã quét {summary.Discovered:N0} tệp trong {summary.Duration.TotalSeconds:0.0} giây · "
                    + $"{summary.ChangedCount:N0} thay đổi";
            return summary;
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task LoadAsync()
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        StatusText = "Đang tải dữ liệu…";

        try
        {
            await EnsureReadyAsync();

            var page = await _repository.ListAsync(200, 0);
            Records.Clear();
            foreach (var record in page)
            {
                Records.Add(new QpnRowViewModel(
                    record.Code,
                    WorkflowStatusLabel(record.Status),
                    record.Status.ToString(),
                    CompletenessLabel(record.Completeness),
                    record.Completeness.ToString(),
                    "Chưa đặt",
                    nameof(DeadlineState.None),
                    0));
            }

            if (_fileIndex is not null)
            {
                var files = await _fileIndex.ListAvailableAsync(500, 0);
                Documents.Clear();
                foreach (var file in files)
                {
                    Documents.Add(new FileRowViewModel(file.FileName, file.Path, file.Extension, file.SizeBytes, file.IsAvailable));
                }
            }

            RecordsView.Refresh();
            SelectedRecord = Records.FirstOrDefault();
            NotifySummaryChanged();
            StatusText = $"{Records.Count} QPN · {Documents.Count} tài liệu · cập nhật lúc {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusText = $"Không tải được dữ liệu. Kiểm tra tệp dữ liệu rồi thử lại. Chi tiết: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task ImportFromFileAsync(string filePath, CodeSourceOptions options, CancellationToken ct = default)
    {
        try
        {
            StatusText = $"Đang nhập từ {Path.GetFileName(filePath)}…";
            await using var stream = File.OpenRead(filePath);
            var rawValues = await _reader.ReadCodesAsync(stream, options, ct);
            var preview = await _importService.PreviewAsync(rawValues, Path.GetFileName(filePath), ct);

            if (!preview.HasNewCodes)
            {
                StatusText =
                    $"Không có QPN mới: {preview.ExistingCount:N0} đã có · "
                    + $"{preview.DuplicateInBatchCount:N0} trùng trong tệp · "
                    + $"{preview.InvalidCount:N0} không hợp lệ.";
                return;
            }

            var result = await _importService.CommitAsync(preview, ct);
            await LoadAsync();
            StatusText = $"Đã nhập {result.Inserted:N0} QPN từ tệp · bỏ qua {result.Skipped:N0} · không hợp lệ {result.Invalid:N0}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Nhập từ tệp thất bại. Dữ liệu hiện có không thay đổi. Chi tiết: {ex.Message}";
        }
    }

    private bool MatchesSearch(object item)
    {
        if (item is not QpnRowViewModel row || string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var query = SearchText.Trim();
        return row.Code.Contains(query, StringComparison.OrdinalIgnoreCase)
            || row.Status.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || row.Completeness.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || row.Deadline.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private async Task EnsureReadyAsync(CancellationToken ct = default)
    {
        if (_schemaReady)
        {
            return;
        }

        await _repository.EnsureSchemaAsync(ct);
        _schemaReady = true;
    }

    private void NotifySummaryChanged()
    {
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(CompleteCount));
        OnPropertyChanged(nameof(MissingDocumentCount));
        OnPropertyChanged(nameof(OverdueCount));
        OnPropertyChanged(nameof(HasRecords));
        OnPropertyChanged(nameof(FilterSummary));
    }

    private static string WorkflowStatusLabel(QpnWorkflowStatus status) => status switch
    {
        QpnWorkflowStatus.New => "Mới",
        QpnWorkflowStatus.InProgress => "Đang xử lý",
        QpnWorkflowStatus.AwaitingCountermeasure => "Chờ đối sách",
        QpnWorkflowStatus.UnderReview => "Đang đánh giá",
        QpnWorkflowStatus.Closed => "Đã đóng",
        QpnWorkflowStatus.Cancelled => "Đã hủy",
        _ => status.ToString(),
    };

    private static string CompletenessLabel(DocumentCompleteness completeness) => completeness switch
    {
        DocumentCompleteness.Complete => "Đủ tài liệu",
        DocumentCompleteness.MissingQpnDocument => "Thiếu tài liệu QPN",
        DocumentCompleteness.MissingCountermeasure => "Thiếu đối sách",
        DocumentCompleteness.MissingAll => "Thiếu cả hai",
        _ => "Chưa xác định",
    };

    private static DefaultServices CreateDefaultServices()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "data");
        var factory = new SqliteConnectionFactory(Path.Combine(root, "qpn.db"));
        var repository = new SqliteQpnRepository(factory);
        var fileIndex = new SqliteFileIndexStore(factory);
        return new DefaultServices(
            repository,
            new QpnImportService(repository),
            new FolderIndexer(fileIndex, new LocalFileSource()),
            fileIndex);
    }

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

internal sealed record DefaultServices(
    IQpnRepository Repository,
    QpnImportService ImportService,
    FolderIndexer FolderIndexer,
    IFileIndexStore FileIndex);

public sealed record NavigationItemViewModel(string Label, string IconGlyph, string Description);

public sealed record QpnRowViewModel(
    string Code,
    string Status,
    string StatusKey,
    string Completeness,
    string CompletenessKey,
    string Deadline,
    string DeadlineKey,
    int DocumentCount);

public sealed record FileRowViewModel(string FileName, string Path, string Extension, long SizeBytes, bool IsAvailable)
{
    public string SizeText => SizeBytes switch
    {
        < 1024 => $"{SizeBytes} B",
        < 1024 * 1024 => $"{SizeBytes / 1024.0:0.#} KB",
        _ => $"{SizeBytes / (1024.0 * 1024):0.#} MB",
    };

    public string Availability => IsAvailable ? "Có sẵn" : "Không đọc được";
}
