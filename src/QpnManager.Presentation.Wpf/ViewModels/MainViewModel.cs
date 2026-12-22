using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using QpnManager.Application.Abstractions;
using QpnManager.Application.Import;
using QpnManager.Application.Matching;
using QpnManager.Application.Reporting;
using QpnManager.Application.Scanning;
using QpnManager.Application.Search;
using QpnManager.Application.Workspace;
using QpnManager.Domain.Matching;
using QpnManager.Domain.Qpn;
using QpnManager.Infrastructure.Files;
using QpnManager.Infrastructure.Import;
using QpnManager.Infrastructure.Matching;
using QpnManager.Infrastructure.Reporting;
using QpnManager.Infrastructure.Scanning;
using QpnManager.Infrastructure.Search;
using QpnManager.Infrastructure.Sqlite;
using QpnManager.Infrastructure.Workspace;
using QpnManager.Office.Abstractions;
using QpnManager.Office.Interop;

namespace QpnManager.Presentation.Wpf.ViewModels;

public enum ScreenKey
{
    Overview,
    DailyList,
    QpnManager,
    Countermeasure,
    Matching,
    Viewer,
    GlobalSearch,
    Deadlines,
    Versions,
    AiAssistant,
    KnowledgeBase,
    Reports,
    ActivityLog,
    FolderMonitor,
    Settings,
    Standardize,
}

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly IQpnRepository _repository;
    private readonly QpnImportService _importService;
    private readonly SqliteWorkspaceStore _workspace;
    internal Task<string> SavePresentationAsync(LinkedDocumentItem source, byte[] bytes)
        => _workspace.SaveEditedPresentationAsync(source, bytes);
    private readonly FolderIndexer _folderIndexer;
    private readonly IFileIndexStore _fileIndex;
    private readonly IWatchFolderStore _watchFolderStore;
    private readonly ScanService _scanService;
    private readonly IMatchingIndexStore _matchingStore;
    private readonly MatchingIndexService _matchingService;
    private readonly ManualLinkService _manualLinkService;
    private readonly IDocumentTextExtractor _textExtractor;
    private readonly DocumentSearchService _searchService;
    private readonly IReportExporter _reportExporter;
    private readonly DatabaseHealthChecker _healthChecker;
    private readonly IDocumentPreviewProvider _pptPreviewProvider;
    private readonly IOfficeEnvironmentProbe _officeProbe;
    private readonly ICodeSourceReader _excelReader = new ExcelCodeSourceReader();
    private readonly List<FolderWatcher> _activeWatchers = [];

    private bool _schemaReady;
    private bool _isLoading;
    private bool _isWatching;
    private string _searchText = string.Empty;
    private string _statusText = "Sẵn sàng";
    private string _globalSearchQuery = string.Empty;
    private string _assistantQuery = string.Empty;
    private string _assistantSummary = "Nhập mã QPN, model, tên lỗi hoặc từ khóa để phân tích cục bộ (100% offline, có dẫn nguồn).";
    private string _knowledgeFilter = string.Empty;
    private string _viewerPreviewText = "Chọn một tài liệu bên trái để xem trước ở chế độ chỉ đọc.";
    private string? _viewerSelectedPath;
    private string? _viewerGeneratedPdfPath;
    private DataView? _viewerExcelTable;
    private string _healthReportText = "Chưa chạy kiểm tra.";
    private string _officeProbeText = "Chưa kiểm tra môi trường Office.";
    private string _qpnFolderPath = string.Empty;
    private string _countermeasureFolderPath = string.Empty;
    private int _indexedFtsFilesCount;

    private NavigationItemViewModel? _selectedScreen;
    private QpnRowViewModel? _selectedRecord;
    private QpnDetailEditorViewModel _detailEditor = new();

    public MainViewModel()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "data");
        _connectionFactory = new SqliteConnectionFactory(Path.Combine(root, "qpn.db"));
        _repository = new SqliteQpnRepository(_connectionFactory);
        _importService = new QpnImportService(_repository);
        _workspace = new SqliteWorkspaceStore(_connectionFactory);
        _fileIndex = new SqliteFileIndexStore(_connectionFactory);
        _watchFolderStore = new SqliteWatchFolderStore(_connectionFactory);
        var fileSource = new LocalFileSource();
        _folderIndexer = new FolderIndexer(_fileIndex, fileSource);
        _scanService = new ScanService(_fileIndex, fileSource, _watchFolderStore);
        _matchingStore = new SqliteMatchingIndexStore(_connectionFactory);
        _matchingService = new MatchingIndexService(_repository, _fileIndex, _matchingStore);
        _manualLinkService = new ManualLinkService(_matchingStore);
        _textExtractor = new OpenXmlDocumentTextExtractor();
        var searchStore = new SqliteDocumentSearchStore(_connectionFactory);
        _searchService = new DocumentSearchService(_fileIndex, _textExtractor, searchStore, _workspace);
        _reportExporter = new ExcelReportExporter();
        _healthChecker = new DatabaseHealthChecker(_connectionFactory);
        _pptPreviewProvider = new PowerPointComPreviewProvider();
        _officeProbe = new OfficeEnvironmentProbe();

        NavigationItems =
        [
            new(ScreenKey.Overview, "Tổng quan", "\uE80F", "Theo dõi tình trạng QPN và các ưu tiên cần xử lý."),
            new(ScreenKey.DailyList, "Danh sách QPN hằng ngày", "\uE8FD", "Nhập, theo dõi lô nhập và hoàn tác an toàn danh sách QPN hằng ngày."),
            new(ScreenKey.QpnManager, "Quản lý QPN", "\uE8A5", "Tra cứu, chỉnh sửa chi tiết hồ sơ, trạng thái xử lý và tài liệu liên kết."),
            new(ScreenKey.Standardize, "Chuẩn hóa & ghép", "\uE70F", "Phân loại, chỉnh sửa và xuất báo cáo PowerPoint."),
            new(ScreenKey.Countermeasure, "Quản lý đối sách", "\uE73E", "Theo dõi tài liệu đối sách, gắn tệp đối sách và cập nhật tiến độ."),
            new(ScreenKey.Matching, "Liên kết hồ sơ", "\uE71B", "Chạy ghép tự động, duyệt gợi ý và liên kết thủ công QPN ↔ tài liệu."),
            new(ScreenKey.Viewer, "Xem tài liệu", "\uE890", "Xem trước nội dung PPTX/Excel/Text chỉ đọc và mở tệp gốc bằng Office."),
            new(ScreenKey.GlobalSearch, "Tìm kiếm toàn cục", "\uE721", "Lập chỉ mục FTS5 và tìm kiếm mã QPN, tên tệp, nội dung slide/sheet."),
            new(ScreenKey.Deadlines, "Trung tâm deadline", "\uE823", "Theo dõi và cập nhật mốc hạn Containment / Root Cause / Đối sách / Đóng."),
            new(ScreenKey.Versions, "Lịch sử phiên bản", "\uE81C", "Theo dõi các phiên bản tài liệu theo SHA-256 và nhãn phiên bản."),
            new(ScreenKey.AiAssistant, "Trợ lý AI", "\uE99A", "Tra cứu hồ sơ cục bộ hoặc gửi riêng câu hỏi qua API đã cấu hình."),
            new(ScreenKey.KnowledgeBase, "Cơ sở tri thức", "\uE8F1", "Tra cứu bài học kinh nghiệm, lỗi và nguyên nhân từ các QPN đã ghi nhận."),
            new(ScreenKey.Reports, "Báo cáo", "\uE9D2", "Tổng hợp số liệu chất lượng và xuất báo cáo Excel (.xlsx) nhiều sheet."),
            new(ScreenKey.ActivityLog, "Nhật ký hoạt động", "\uE9D5", "Theo dõi toàn bộ lịch sử nhập, ghép tài liệu, workflow và hệ thống."),
            new(ScreenKey.FolderMonitor, "Giám sát thư mục", "\uE8B7", "Quản lý thư mục theo dõi, quét toàn bộ và bật/tắt giám sát thời gian thực."),
            new(ScreenKey.Settings, "Cài đặt", "\uE713", "Sao lưu SQLite, kiểm tra sức khỏe dữ liệu, môi trường Office và giao diện."),
        ];

        _selectedScreen = NavigationItems[0];
        RecordsView = CollectionViewSource.GetDefaultView(Records);
        RecordsView.Filter = MatchesSearch;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }
    public ObservableCollection<QpnRowViewModel> Records { get; } = [];
    public ObservableCollection<QpnRowViewModel> CountermeasureQueue { get; } = [];
    public ObservableCollection<QpnRowViewModel> KnowledgeItems { get; } = [];
    public ObservableCollection<FileRowViewModel> Documents { get; } = [];
    public ObservableCollection<FileRowViewModel> QpnFolderFiles { get; } = [];
    public ObservableCollection<FileRowViewModel> CountermeasureFolderFiles { get; } = [];
    public ObservableCollection<LinkedDocumentItem> SelectedRecordLinks { get; } = [];
    public ObservableCollection<LinkedDocumentItem> CountermeasureLinks { get; } = [];
    public ObservableCollection<LinkedDocumentItem> AllLinks { get; } = [];
    public ObservableCollection<MatchingCandidate> MatchingCandidates { get; } = [];
    public ObservableCollection<ImportBatchRecord> ImportBatches { get; } = [];
    public ObservableCollection<DeadlineItem> Deadlines { get; } = [];
    public ObservableCollection<DocumentVersionItem> DocumentVersions { get; } = [];
    public ObservableCollection<SearchHit> SearchHits { get; } = [];
    public ObservableCollection<AssistantCitation> AssistantCitations { get; } = [];
    public ObservableCollection<ActivityLogItem> ActivityLogs { get; } = [];
    public ObservableCollection<WatchFolder> WatchFolders { get; } = [];
    public ObservableCollection<BackupHistoryItem> Backups { get; } = [];

    public ICollectionView RecordsView { get; }

    public IReadOnlyList<QpnWorkflowStatus> WorkflowStatuses { get; } = Enum.GetValues<QpnWorkflowStatus>();
    public IReadOnlyList<DeadlineStage> DeadlineStages { get; } = Enum.GetValues<DeadlineStage>();
    public IReadOnlyList<string> LinkTypes { get; } = ["Qpn", "Countermeasure"];

    public string DatabasePath => _connectionFactory.DatabasePath;
    internal FinalBatch FinalReports => new(_connectionFactory);
    public string Title => SelectedScreen?.Label ?? "QPN Manager";
    public string CurrentSectionDescription => SelectedScreen?.Description ?? "Không gian quản lý chất lượng cục bộ.";
    public string VersionText => "v1.0.0 · portable";

    public sealed record MonthStat(string Month, int Total, int Closed, double TotalHeight, double ClosedHeight);
    public IReadOnlyList<MonthStat> Months { get; private set; } = [];
    public int InProgressCount => TotalCount - ClosedCount;
    public int MissingQpnOnly => MissingDocumentCount - MissingCountermeasureCount;
    public string CompletenessPercent => TotalCount == 0 ? "—" : $"{100d * CompleteCount / TotalCount:0}%";
    // A 116px circle with a 12px stroke has a centreline circumference of 104π.
    public System.Windows.Media.DoubleCollection CompleteArc =>
        [104 * Math.PI / 12 * CompleteCount / Math.Max(1, TotalCount), 32];
    public System.Windows.Media.DoubleCollection PartialArc =>
        [104 * Math.PI / 12 * (CompleteCount + MissingCountermeasureCount) / Math.Max(1, TotalCount), 32];

    public int TotalCount => Records.Count;
    public int CompleteCount => Records.Count(r => r.Completeness == DocumentCompleteness.Complete);
    public int MissingDocumentCount => Records.Count(r => r.Completeness != DocumentCompleteness.Complete);
    public int MissingCountermeasureCount => Records.Count(r => r.Completeness is DocumentCompleteness.MissingCountermeasure or DocumentCompleteness.MissingAll or DocumentCompleteness.Unknown);
    public int OverdueCount => Deadlines.Count(d => d.State == DeadlineState.Overdue);
    public int DueSoonCount => Deadlines.Count(d => d.State == DeadlineState.DueSoon);
    public int ClosedCount => Records.Count(r => r.Status == QpnWorkflowStatus.Closed);
    public int IndexedFtsFilesCount
    {
        get => _indexedFtsFilesCount;
        private set => Set(ref _indexedFtsFilesCount, value);
    }

    public bool HasRecords => !RecordsView.IsEmpty;
    public bool CanStartOperation => !IsLoading;

    public string FilterSummary => string.IsNullOrWhiteSpace(SearchText)
        ? $"Đang hiển thị {TotalCount:N0} QPN"
        : $"Tìm thấy {RecordsView.Cast<object>().Count():N0} kết quả";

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

    public bool IsWatching
    {
        get => _isWatching;
        private set
        {
            if (Set(ref _isWatching, value))
            {
                OnPropertyChanged(nameof(WatchStatusLabel));
            }
        }
    }

    public string WatchStatusLabel => IsWatching ? $"Đang giám sát ({_activeWatchers.Count} thư mục)" : "Đang tắt giám sát tự động";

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
                OnPropertyChanged(nameof(HasRecords));
                OnPropertyChanged(nameof(FilterSummary));
            }
        }
    }

    public string GlobalSearchQuery
    {
        get => _globalSearchQuery;
        set => Set(ref _globalSearchQuery, value);
    }

    public string AssistantQuery
    {
        get => _assistantQuery;
        set => Set(ref _assistantQuery, value);
    }

    public string AssistantSummary
    {
        get => _assistantSummary;
        private set => Set(ref _assistantSummary, value);
    }

    public string KnowledgeFilter
    {
        get => _knowledgeFilter;
        set
        {
            if (Set(ref _knowledgeFilter, value))
            {
                RebuildKnowledgeItems();
            }
        }
    }

    public string ViewerPreviewText
    {
        get => _viewerPreviewText;
        private set => Set(ref _viewerPreviewText, value);
    }

    public string? ViewerSelectedPath
    {
        get => _viewerSelectedPath;
        private set => Set(ref _viewerSelectedPath, value);
    }

    public string? ViewerGeneratedPdfPath
    {
        get => _viewerGeneratedPdfPath;
        private set => Set(ref _viewerGeneratedPdfPath, value);
    }

    public DataView? ViewerExcelTable
    {
        get => _viewerExcelTable;
        private set => Set(ref _viewerExcelTable, value);
    }

    public string HealthReportText
    {
        get => _healthReportText;
        private set => Set(ref _healthReportText, value);
    }

    public string OfficeProbeText
    {
        get => _officeProbeText;
        private set => Set(ref _officeProbeText, value);
    }

    public string QpnFolderPath
    {
        get => _qpnFolderPath;
        private set => Set(ref _qpnFolderPath, value);
    }

    public string CountermeasureFolderPath
    {
        get => _countermeasureFolderPath;
        private set => Set(ref _countermeasureFolderPath, value);
    }

    public void NavigateTo(ScreenKey key)
        => SelectedScreen = NavigationItems.FirstOrDefault(n => n.Key == key) ?? SelectedScreen;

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
        set
        {
            if (Set(ref _selectedRecord, value))
            {
                _ = LoadSelectedRecordDetailsAsync(value);
            }
        }
    }

    public QpnDetailEditorViewModel DetailEditor
    {
        get => _detailEditor;
        private set => Set(ref _detailEditor, value);
    }

    internal ImportQpnViewModel CreateImportViewModel()
        => new(_importService, EnsureReadyAsync);

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (IsLoading)
        {
            return;
        }

        IsLoading = true;
        StatusText = "Đang tải dữ liệu…";

        try
        {
            await EnsureReadyAsync(ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"{Records.Count:N0} QPN · {Documents.Count:N0} tệp · {MatchingCandidates.Count:N0} gợi ý ghép · cập nhật lúc {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusText = $"Không tải được dữ liệu: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task ReloadAllCollectionsAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var selectedCode = SelectedRecord?.Code;

        var overview = await _workspace.ListOverviewAsync(includeArchived: false, limit: 5000, ct);
        var today = DateTime.Today;
        var months = Enumerable.Range(-4, 5).Select(offset =>
        {
            var date = new DateTime(today.Year, today.Month, 1).AddMonths(offset);
            var cohort = overview.Where(q => q.CreatedAt.LocalDateTime >= date && q.CreatedAt.LocalDateTime < date.AddMonths(1)).ToList();
            return (date, total: cohort.Count, closed: cohort.Count(q => q.Status == QpnWorkflowStatus.Closed));
        }).ToArray();
        var scale = 82d / Math.Max(1, months.Max(m => m.total));
        Months = months.Select(m => new MonthStat(m.date.ToString("MM/yy"), m.total, m.closed,
            m.total * scale, m.closed * scale)).ToArray();
        Records.Clear();
        CountermeasureQueue.Clear();
        foreach (var item in overview)
        {
            var row = QpnRowViewModel.FromOverview(item, now);
            Records.Add(row);
            if (item.Completeness is DocumentCompleteness.MissingCountermeasure or DocumentCompleteness.MissingAll or DocumentCompleteness.Unknown
                || item.Status is QpnWorkflowStatus.AwaitingCountermeasure or QpnWorkflowStatus.UnderReview
                || item.CountermeasureDocumentCount > 0)
            {
                CountermeasureQueue.Add(row);
            }
        }

        RebuildKnowledgeItems();

        var files = await _fileIndex.ListAvailableAsync(2000, 0, ct);
        Documents.Clear();
        foreach (var f in files)
        {
            Documents.Add(new FileRowViewModel(f.Id, f.FileName, f.Path, f.Extension, f.SizeBytes, f.IsAvailable));
        }

        var candidates = await _matchingStore.ListCandidatesAsync(ct: ct);
        MatchingCandidates.Clear();
        foreach (var c in candidates)
        {
            MatchingCandidates.Add(c);
        }

        var links = await _workspace.ListAllLinksAsync(ct: ct);
        AllLinks.Clear();
        CountermeasureLinks.Clear();
        foreach (var l in links)
        {
            AllLinks.Add(l);
            if (string.Equals(l.LinkType, "Countermeasure", StringComparison.OrdinalIgnoreCase))
            {
                CountermeasureLinks.Add(l);
            }
        }

        var batches = await _workspace.ListImportBatchesAsync(100, ct);
        ImportBatches.Clear();
        foreach (var b in batches)
        {
            ImportBatches.Add(b);
        }

        var deadlines = await _workspace.ListDeadlinesAsync(now, ct);
        Deadlines.Clear();
        foreach (var d in deadlines)
        {
            Deadlines.Add(d);
        }

        var versions = await _workspace.ListDocumentVersionsAsync(500, ct);
        DocumentVersions.Clear();
        foreach (var v in versions)
        {
            DocumentVersions.Add(v);
        }

        var activities = await _workspace.ListActivityAsync(300, ct);
        ActivityLogs.Clear();
        foreach (var a in activities)
        {
            ActivityLogs.Add(a);
        }

        var folders = await _watchFolderStore.ListAllAsync(ct);
        WatchFolders.Clear();
        foreach (var wf in folders)
        {
            WatchFolders.Add(wf);
        }

        var qpnSetting = await _workspace.GetSettingAsync("qpn_folder_path", ct);
        if (string.IsNullOrWhiteSpace(qpnSetting))
        {
            qpnSetting = folders.FirstOrDefault(w => string.Equals(w.Kind, "Qpn", StringComparison.OrdinalIgnoreCase))?.Path;
        }

        var cmSetting = await _workspace.GetSettingAsync("countermeasure_folder_path", ct);
        if (string.IsNullOrWhiteSpace(cmSetting))
        {
            cmSetting = folders.FirstOrDefault(w => string.Equals(w.Kind, "Countermeasure", StringComparison.OrdinalIgnoreCase))?.Path;
        }

        QpnFolderPath = qpnSetting ?? string.Empty;
        CountermeasureFolderPath = cmSetting ?? string.Empty;

        PopulateFolderFiles(QpnFolderFiles, Documents, QpnFolderPath);
        PopulateFolderFiles(CountermeasureFolderFiles, Documents, CountermeasureFolderPath);

        var backups = await _workspace.ListBackupsAsync(50, ct);
        Backups.Clear();
        foreach (var bk in backups)
        {
            Backups.Add(bk);
        }

        IndexedFtsFilesCount = await _searchService.CountIndexedFilesAsync(ct);

        RecordsView.Refresh();
        SelectedRecord = Records.FirstOrDefault(r => string.Equals(r.Code, selectedCode, StringComparison.Ordinal))
            ?? Records.FirstOrDefault();
        NotifySummaryChanged();
    }

    private void RebuildKnowledgeItems()
    {
        KnowledgeItems.Clear();
        var q = KnowledgeFilter.Trim();
        foreach (var r in Records)
        {
            var hasKnowledge = !string.IsNullOrWhiteSpace(r.Defect)
                || !string.IsNullOrWhiteSpace(r.Cause)
                || !string.IsNullOrWhiteSpace(r.Improvement)
                || !string.IsNullOrWhiteSpace(r.Note)
                || r.Status == QpnWorkflowStatus.Closed;
            if (!hasKnowledge)
            {
                continue;
            }

            if (q.Length > 0 &&
                !r.Code.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !(r.Model?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) &&
                !(r.Customer?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) &&
                !(r.Defect?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) &&
                !(r.Cause?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) &&
                !(r.Improvement?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                continue;
            }

            KnowledgeItems.Add(r);
        }
    }

    internal async Task RefreshEditedLinksAsync(LinkedDocumentItem source)
    {
        var links = await _workspace.ListLinksForQpnAsync(source.QpnId);
        if (SelectedRecord?.Id != source.QpnId) return;
        SelectedRecordLinks.Clear();
        foreach (var link in links.OrderByDescending(l => l.LinkId))
            SelectedRecordLinks.Add(link);
    }

    private async Task LoadSelectedRecordDetailsAsync(QpnRowViewModel? row)
    {
        SelectedRecordLinks.Clear();
        if (row is null)
        {
            DetailEditor = new QpnDetailEditorViewModel();
            return;
        }

        DetailEditor = QpnDetailEditorViewModel.FromRow(row);
        try
        {
            var links = await _workspace.ListLinksForQpnAsync(row.Id);
            if (SelectedRecord != row) return;
            foreach (var link in links)
            {
                SelectedRecordLinks.Add(link);
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Không đọc được liên kết QPN {row.Code}: {ex.Message}";
        }
    }

    public async Task SaveSelectedRecordDetailsAsync(CancellationToken ct = default)
    {
        if (SelectedRecord is null)
        {
            return;
        }

        await RunOperationAsync("Đang lưu chi tiết QPN…", async () =>
        {
            var now = DateTimeOffset.UtcNow;
            DateOnly? occurred = null;
            if (!string.IsNullOrWhiteSpace(DetailEditor.OccurredOnText) &&
                DateOnly.TryParse(DetailEditor.OccurredOnText.Trim(), CultureInfo.InvariantCulture, out var d))
            {
                occurred = d;
            }

            int? qty = null;
            if (!string.IsNullOrWhiteSpace(DetailEditor.QuantityText) &&
                int.TryParse(DetailEditor.QuantityText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedQty))
            {
                qty = parsedQty;
            }

            var details = new QpnRecordDetails(
                NullIfEmpty(DetailEditor.Model),
                NullIfEmpty(DetailEditor.PartNumber),
                NullIfEmpty(DetailEditor.Customer),
                NullIfEmpty(DetailEditor.Process),
                occurred,
                NullIfEmpty(DetailEditor.Defect),
                qty,
                NullIfEmpty(DetailEditor.Cause),
                NullIfEmpty(DetailEditor.Improvement));

            await _repository.SaveDetailsAsync(SelectedRecord.Code, details, now, ct);
            await _workspace.UpdateQpnWorkflowAsync(
                SelectedRecord.Id,
                DetailEditor.Status,
                NullIfEmpty(DetailEditor.Note),
                DetailEditor.IsPinned,
                DetailEditor.IsArchived,
                now,
                ct);

            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã lưu hồ sơ QPN {SelectedRecord.Code}.";
        });
    }

    public async Task ImportFromFileAsync(string filePath, CodeSourceOptions options, CancellationToken ct = default)
    {
        await RunOperationAsync($"Đang nhập từ {Path.GetFileName(filePath)}…", async () =>
        {
            var rawValues = await Task.Run(async () =>
            {
                await using var stream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                return await _excelReader.ReadCodesAsync(stream, options, ct);
            }, ct);

            var preview = await _importService.PreviewAsync(rawValues, Path.GetFileName(filePath), ct);
            if (!preview.HasNewCodes)
            {
                StatusText = $"Không có QPN mới: {preview.ExistingCount:N0} đã có · {preview.DuplicateInBatchCount:N0} trùng · {preview.InvalidCount:N0} lỗi.";
                return;
            }

            var result = await _importService.CommitAsync(preview, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã nhập {result.Inserted:N0} QPN từ tệp · bỏ qua {result.Skipped:N0} · lỗi {result.Invalid:N0}.";
        });
    }

    public async Task UndoImportBatchAsync(long batchId, CancellationToken ct = default)
    {
        await RunOperationAsync($"Đang hoàn tác lô nhập #{batchId}…", async () =>
        {
            var deleted = await _importService.UndoAsync(batchId, ct);
            await _workspace.LogActivityAsync("UndoImport", $"Hoàn tác lô #{batchId}: đã xóa {deleted} QPN chưa dùng", null, DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Hoàn tác lô #{batchId}: đã xóa {deleted:N0} QPN chưa có tài liệu/chi tiết.";
        });
    }

    public async Task SetQpnFolderAsync(string folderPath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return;
        }

        await RunOperationAsync($"Đang cấu hình & quét thư mục QPN: {folderPath}…", async () =>
        {
            var normalized = PathSemantics.Normalize(folderPath);
            var now = DateTimeOffset.UtcNow;
            await _workspace.SetSettingAsync("qpn_folder_path", normalized, now, ct);
            await _watchFolderStore.AddAsync(normalized, "Qpn", recursive: true, ct);
            QpnFolderPath = normalized;
            await _workspace.LogActivityAsync("Settings", $"Chọn thư mục QPN: {normalized}", null, now, ct);
            await ScanConfiguredFoldersCoreAsync(ct);
        });
    }

    public async Task SetCountermeasureFolderAsync(string folderPath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            return;
        }

        await RunOperationAsync($"Đang cấu hình & quét thư mục Đối sách: {folderPath}…", async () =>
        {
            var normalized = PathSemantics.Normalize(folderPath);
            var now = DateTimeOffset.UtcNow;
            await _workspace.SetSettingAsync("countermeasure_folder_path", normalized, now, ct);
            await _watchFolderStore.AddAsync(normalized, "Countermeasure", recursive: true, ct);
            CountermeasureFolderPath = normalized;
            await _workspace.LogActivityAsync("Settings", $"Chọn thư mục Đối sách: {normalized}", null, now, ct);
            await ScanConfiguredFoldersCoreAsync(ct);
        });
    }

    public async Task ScanConfiguredFoldersAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(QpnFolderPath) && string.IsNullOrWhiteSpace(CountermeasureFolderPath))
        {
            StatusText = "Chưa cấu hình thư mục QPN hoặc Đối sách. Vào mục Cài đặt để chọn thư mục.";
            return;
        }

        await RunOperationAsync("Đang quét thư mục QPN & Đối sách…", () => ScanConfiguredFoldersCoreAsync(ct));
    }

    private async Task ScanConfiguredFoldersCoreAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var totalDiscovered = 0;
        var totalChanged = 0;

        if (!string.IsNullOrWhiteSpace(QpnFolderPath))
        {
            var qpnSummary = await _folderIndexer.ScanAsync(QpnFolderPath, ct: ct);
            totalDiscovered += qpnSummary.Discovered;
            totalChanged += qpnSummary.ChangedCount;
        }

        if (!string.IsNullOrWhiteSpace(CountermeasureFolderPath))
        {
            var cmSummary = await _folderIndexer.ScanAsync(CountermeasureFolderPath, ct: ct);
            totalDiscovered += cmSummary.Discovered;
            totalChanged += cmSummary.ChangedCount;
        }

        await _workspace.SyncDocumentVersionsAsync(now, ct);
        await _matchingService.IndexAllAsync(ct);

        if (!string.IsNullOrWhiteSpace(CountermeasureFolderPath))
        {
            await AutoLinkCountermeasureFolderAsync(CountermeasureFolderPath, now, ct);
        }

        await _workspace.RecalculateAllCompletenessAsync(now, ct);
        await _workspace.LogActivityAsync("Scan", $"Quét thư mục QPN/Đối sách: {totalDiscovered} tệp ({totalChanged} thay đổi)", null, now, ct);
        await ReloadAllCollectionsAsync(ct);
        StatusText = $"Đã quét {totalDiscovered:N0} tệp ({totalChanged:N0} thay đổi) · QPN: {QpnFolderFiles.Count:N0} tệp · Đối sách: {CountermeasureFolderFiles.Count:N0} tệp.";
    }

    private async Task AutoLinkCountermeasureFolderAsync(string cmRoot, DateTimeOffset now, CancellationToken ct)
    {
        var matcher = new ExactFilenameMatcher();
        var records = await _repository.ListAsync(5000, 0, ct);
        var byCode = records.ToDictionary(r => r.Identifier.Code, r => r.Id, StringComparer.Ordinal);
        var files = await _fileIndex.ListUnderRootAsync(cmRoot, recursive: true, ct);

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if (!file.IsAvailable)
            {
                continue;
            }

            foreach (var token in matcher.Scan(file.FileName))
            {
                if (byCode.TryGetValue(token.Identifier.Code, out var qpnId))
                {
                    await _workspace.AddOrConfirmLinkAsync(
                        qpnId,
                        file.Id,
                        "Countermeasure",
                        "auto-folder",
                        "Tự ghép từ thư mục Đối sách",
                        now,
                        ct);
                }
            }
        }
    }

    private static void PopulateFolderFiles(
        ObservableCollection<FileRowViewModel> target,
        IEnumerable<FileRowViewModel> allDocuments,
        string? rootFolder)
    {
        target.Clear();
        if (string.IsNullOrWhiteSpace(rootFolder))
        {
            return;
        }

        var normalized = PathSemantics.Normalize(rootFolder);
        var prefix = normalized.EndsWith(Path.DirectorySeparatorChar)
            ? normalized
            : normalized + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        foreach (var doc in allDocuments)
        {
            if (doc.Path.StartsWith(prefix, comparison))
            {
                target.Add(doc);
            }
        }
    }

    public async Task<ScanSummary> ScanFolderAsync(string rootPath, CancellationToken ct = default)
    {
        ScanSummary? result = null;
        await RunOperationAsync($"Đang quét {rootPath}…", async () =>
        {
            await _watchFolderStore.AddAsync(rootPath, "General", recursive: true, ct);
            result = await _folderIndexer.ScanAsync(rootPath, ct: ct);
            if (!result.RootMissing)
            {
                await _workspace.SyncDocumentVersionsAsync(DateTimeOffset.UtcNow, ct);
                await _matchingService.IndexAllAsync(ct);
                await _workspace.RecalculateAllCompletenessAsync(DateTimeOffset.UtcNow, ct);
                await _workspace.LogActivityAsync("Scan", $"Quét {rootPath}: {result.Discovered} tệp ({result.ChangedCount} thay đổi)", null, DateTimeOffset.UtcNow, ct);
                await ReloadAllCollectionsAsync(ct);
            }

            StatusText = result.RootMissing
                ? "Không tìm thấy thư mục đã chọn."
                : $"Đã quét {result.Discovered:N0} tệp · {result.ChangedCount:N0} thay đổi · đã tự ghép tài liệu.";
        });

        return result ?? ScanSummary.MissingRoot(rootPath, TimeSpan.Zero);
    }

    public async Task ScanAllWatchFoldersAsync(CancellationToken ct = default)
    {
        await RunOperationAsync("Đang quét toàn bộ thư mục giám sát…", async () =>
        {
            var summaries = await _scanService.ScanAllAsync(ct);
            var totalDiscovered = summaries.Sum(s => s.Discovered);
            var totalChanged = summaries.Sum(s => s.ChangedCount);
            await _workspace.SyncDocumentVersionsAsync(DateTimeOffset.UtcNow, ct);
            await _matchingService.IndexAllAsync(ct);
            await _workspace.RecalculateAllCompletenessAsync(DateTimeOffset.UtcNow, ct);
            await _workspace.LogActivityAsync("ScanAll", $"Quét {summaries.Count} thư mục: {totalDiscovered} tệp ({totalChanged} thay đổi)", null, DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã quét {summaries.Count} thư mục: {totalDiscovered:N0} tệp, {totalChanged:N0} thay đổi.";
        });
    }

    public async Task AddWatchFolderAsync(string path, string kind, bool recursive, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang thêm thư mục giám sát…", async () =>
        {
            await _watchFolderStore.AddAsync(path, kind, recursive, ct);
            await _workspace.LogActivityAsync("WatchFolder", $"Thêm thư mục giám sát: {path}", kind, DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã thêm thư mục {path}.";
        });
    }

    public async Task ToggleWatchFolderAsync(WatchFolder folder, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang cập nhật thư mục giám sát…", async () =>
        {
            await _watchFolderStore.SetEnabledAsync(folder.Id, !folder.IsEnabled, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã {(!folder.IsEnabled ? "bật" : "tắt")} thư mục {folder.Path}.";
        });
    }

    public async Task RemoveWatchFolderAsync(WatchFolder folder, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang gỡ thư mục giám sát…", async () =>
        {
            await _watchFolderStore.RemoveAsync(folder.Id, ct);
            await _workspace.LogActivityAsync("WatchFolder", $"Gỡ thư mục giám sát: {folder.Path}", null, DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã gỡ thư mục {folder.Path} (file gốc không bị ảnh hưởng).";
        });
    }

    public void ToggleLiveWatching()
    {
        if (IsWatching)
        {
            StopWatchers();
            StatusText = "Đã dừng giám sát thư mục thời gian thực.";
            return;
        }

        StopWatchers();
        foreach (var folder in WatchFolders.Where(f => f.IsEnabled && Directory.Exists(f.Path)))
        {
            var watcher = new FolderWatcher(
                folder.Path,
                folder.Recursive,
                TimeSpan.FromSeconds(2),
                async (batch, token) =>
                {
                    await _folderIndexer.ScanAsync(batch.RootPath, new ScanOptions { Recursive = folder.Recursive }, token);
                    await _workspace.SyncDocumentVersionsAsync(DateTimeOffset.UtcNow, token);
                    await _matchingService.IndexAllAsync(token);
                    await _workspace.RecalculateAllCompletenessAsync(DateTimeOffset.UtcNow, token);
                    await System.Windows.Application.Current.Dispatcher.InvokeAsync(async () => await LoadAsync());
                },
                ex => System.Windows.Application.Current.Dispatcher.Invoke(() => StatusText = $"Lỗi watcher ({folder.Path}): {ex.Message}"));
            watcher.Start();
            _activeWatchers.Add(watcher);
        }

        IsWatching = _activeWatchers.Count > 0;
        StatusText = IsWatching
            ? $"Đang giám sát {_activeWatchers.Count} thư mục thời gian thực."
            : "Không có thư mục hợp lệ để bật giám sát.";
    }

    public async Task RunAutoMatchingAsync(CancellationToken ct = default)
    {
        await RunOperationAsync("Đang chạy ghép tài liệu tự động…", async () =>
        {
            var summary = await _matchingService.IndexAllAsync(ct);
            await _workspace.RecalculateAllCompletenessAsync(DateTimeOffset.UtcNow, ct);
            await _workspace.LogActivityAsync("Matching", $"Ghép tự động: {summary.ExactLinks} exact, {summary.Candidates} gợi ý", null, DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Ghép xong {summary.FilesScanned:N0} tệp: {summary.ExactLinks:N0} khớp chính xác · {summary.Candidates:N0} gợi ý chờ duyệt.";
        });
    }

    public async Task ConfirmCandidateAsync(MatchingCandidate candidate, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang xác nhận liên kết…", async () =>
        {
            await _manualLinkService.ConfirmAsync(candidate.QpnId, candidate.FileIndexId, "operator", "Xác nhận từ danh sách gợi ý", ct);
            await _workspace.RecalculateAllCompletenessAsync(DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã xác nhận liên kết {candidate.QpnCode} ↔ {candidate.FileName}.";
        });
    }

    public async Task RejectCandidateAsync(MatchingCandidate candidate, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang từ chối gợi ý…", async () =>
        {
            await _manualLinkService.RejectAsync(candidate.QpnId, candidate.FileIndexId, "operator", "Từ chối từ UI", ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã từ chối gợi ý {candidate.QpnCode} ↔ {candidate.FileName}.";
        });
    }

    public async Task AddManualLinkAsync(long qpnId, long fileIndexId, string linkType, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang gắn tài liệu…", async () =>
        {
            await _workspace.AddOrConfirmLinkAsync(qpnId, fileIndexId, linkType, "operator", "Liên kết thủ công", DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã gắn tài liệu ({linkType}) thành công.";
        });
    }

    public async Task RemoveLinkAsync(LinkedDocumentItem link, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang gỡ liên kết…", async () =>
        {
            await _workspace.RemoveLinkAsync(link.QpnId, link.FileIndexId, link.LinkType, "operator", "Gỡ liên kết từ UI", DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã gỡ liên kết {link.QpnCode} ↔ {link.FileName}.";
        });
    }

    public async Task AddDeadlineAsync(long qpnId, string kind, DateTime dueDate, DeadlineStage stage, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang thêm deadline…", async () =>
        {
            var due = new DateTimeOffset(dueDate.Year, dueDate.Month, dueDate.Day, 17, 0, 0, DateTimeOffset.Now.Offset);
            await _workspace.AddDeadlineAsync(qpnId, kind, due, stage, DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã tạo deadline ({kind}) hạn {dueDate:yyyy-MM-dd}.";
        });
    }

    public async Task AdvanceDeadlineAsync(DeadlineItem item, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang chuyển giai đoạn deadline…", async () =>
        {
            var next = DeadlineRules.Next(item.Stage);
            await _workspace.UpdateDeadlineStageAsync(item.Id, next, null, DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Deadline {item.QpnCode} → {next}.";
        });
    }

    public async Task DeleteDeadlineAsync(DeadlineItem item, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang xóa deadline…", async () =>
        {
            await _workspace.DeleteDeadlineAsync(item.Id, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã xóa deadline #{item.Id}.";
        });
    }

    public async Task SyncVersionsAsync(CancellationToken ct = default)
    {
        await RunOperationAsync("Đang đồng bộ phiên bản theo SHA-256…", async () =>
        {
            var added = await _workspace.SyncDocumentVersionsAsync(DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã ghi nhận thêm {added:N0} phiên bản tài liệu mới.";
        });
    }

    public async Task UpdateVersionLabelAsync(DocumentVersionItem item, string label, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang cập nhật nhãn phiên bản…", async () =>
        {
            await _workspace.UpdateVersionLabelAsync(item.Id, label, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã đặt nhãn \"{label}\" cho {item.FileName}.";
        });
    }

    public async Task IndexFtsAsync(CancellationToken ct = default)
    {
        await RunOperationAsync("Đang trích xuất nội dung PPTX/Excel vào FTS5…", async () =>
        {
            var summary = await _searchService.IndexAllAvailableFilesAsync(ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã lập chỉ mục FTS5: {summary.FilesIndexed}/{summary.FilesScanned} tệp ({summary.UnitsStored} slide/sheet, lỗi {summary.Failed}).";
        });
    }

    public async Task RunGlobalSearchAsync(CancellationToken ct = default)
    {
        await RunOperationAsync($"Đang tìm \"{GlobalSearchQuery}\"…", async () =>
        {
            var hits = await _searchService.SearchAsync(GlobalSearchQuery, 150, ct);
            SearchHits.Clear();
            foreach (var h in hits)
            {
                SearchHits.Add(h);
            }

            StatusText = $"Tìm kiếm toàn cục: {hits.Count:N0} kết quả cho \"{GlobalSearchQuery}\".";
        });
    }

    internal async Task AskApiAsync(WorkspaceApi api, CancellationToken ct = default)
    {
        var query = AssistantQuery;
        await RunOperationAsync("Đang hỏi qua API…", async () =>
        {
            AssistantCitations.Clear();
            AssistantSummary = "";
            try { AssistantSummary = await api.AskAsync(query, ct); }
            catch (Exception) { AssistantSummary = "Không nhận được phản hồi hợp lệ. Kiểm tra kết nối và cấu hình API."; }
            StatusText = $"Trợ lý AI · {api.Model}";
        });
    }

    public async Task AskLocalAssistantAsync(CancellationToken ct = default)
    {
        await RunOperationAsync("Đang truy xuất cục bộ (Offline RAG)…", async () =>
        {
            var answer = await _searchService.AskLocalAsync(AssistantQuery, ct);
            AssistantSummary = answer.Summary;
            AssistantCitations.Clear();
            foreach (var c in answer.Citations)
            {
                AssistantCitations.Add(c);
            }

            StatusText = $"Trợ lý cục bộ: tìm thấy {answer.Citations.Count} nguồn tham chiếu.";
        });
    }

    public async Task PreviewFileAsync(string filePath, bool exportPdfViaPowerPoint = false, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            ViewerPreviewText = "Tệp không tồn tại hoặc ổ đĩa chưa kết nối.";
            ViewerExcelTable = null;
            return;
        }

        await RunOperationAsync($"Đang xem trước {Path.GetFileName(filePath)}…", async () =>
        {
            ViewerSelectedPath = filePath;
            ViewerGeneratedPdfPath = null;
            ViewerExcelTable = null;

            var ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext is ".xlsx" or ".xls")
            {
                var sheets = await Task.Run(async () =>
                {
                    await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    return await _excelReader.ListSheetsAsync(stream, previewRowCount: 50, ct);
                }, ct);

                if (sheets.Count > 0)
                {
                    var first = sheets[0];
                    var dt = new DataTable();
                    for (var c = 0; c < first.ColumnCount; c++)
                    {
                        dt.Columns.Add($"C{c + 1}");
                    }

                    foreach (var row in first.PreviewRows)
                    {
                        dt.Rows.Add(row.Cast<object?>().Select(v => v ?? DBNull.Value).ToArray());
                    }

                    ViewerExcelTable = dt.DefaultView;
                    ViewerPreviewText = $"Excel Quick View — Sheet '{first.Name}' ({first.RowCount} dòng, {first.ColumnCount} cột; hiển thị tối đa 50 dòng đầu). Tổng số sheet: {sheets.Count}.";
                    StatusText = $"Đang xem nhanh Excel: {Path.GetFileName(filePath)}";
                    return;
                }
            }

            if (exportPdfViaPowerPoint && _pptPreviewProvider.CanHandle(filePath))
            {
                var pdf = await _pptPreviewProvider.RenderAsync(filePath, new PreviewRequest(), ct);
                if (pdf.Kind == PreviewKind.Pdf && !string.IsNullOrEmpty(pdf.Path))
                {
                    ViewerGeneratedPdfPath = pdf.Path;
                    ViewerPreviewText = $"Đã xuất PDF xem trước an toàn (macro disabled, read-only) tại:\n{pdf.Path}\n\nNhấn 'Mở PDF xem trước' để mở bằng trình xem PDF mặc định.";
                    StatusText = $"Đã xuất PDF xem trước cho {Path.GetFileName(filePath)}.";
                    return;
                }

                ViewerPreviewText = $"Không xuất được PDF qua PowerPoint COM: {pdf.Error}";
                return;
            }

            var units = await _textExtractor.ExtractAsync(filePath, ct);
            if (units.Count == 0)
            {
                ViewerPreviewText = $"Không có văn bản trích xuất được từ {Path.GetFileName(filePath)}. Nhấn 'Mở bằng ứng dụng gốc' để xem bằng Office.";
            }
            else
            {
                ViewerPreviewText = string.Join("\n\n────────────────────────\n", units.Select(u => $"[{u.UnitRef}]\n{u.Body}"));
            }

            StatusText = $"Đang xem trước chỉ đọc: {Path.GetFileName(filePath)} ({units.Count} phần).";
        });
    }

    public async Task ExportExcelReportAsync(string outputPath, CancellationToken ct = default)
    {
        await RunOperationAsync("Đang xuất báo cáo Excel (.xlsx)…", async () =>
        {
            var now = DateTimeOffset.UtcNow;
            var overview = await _workspace.ListOverviewAsync(includeArchived: false, limit: 10_000, ct);
            var deadlines = await _workspace.ListDeadlinesAsync(now, ct);
            var summary = await _reportExporter.ExportExcelAsync(outputPath, overview, deadlines, now, ct);
            await _workspace.LogActivityAsync("Report", $"Xuất báo cáo Excel: {Path.GetFileName(outputPath)} ({summary.TotalQpn} QPN)", outputPath, now, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã xuất báo cáo Excel ({summary.TotalQpn:N0} QPN) tới {outputPath}.";
        });
    }

    public async Task RunBackupNowAsync(CancellationToken ct = default)
    {
        await RunOperationAsync("Đang sao lưu cơ sở dữ liệu SQLite…", async () =>
        {
            var path = await _connectionFactory.BackupAsync(ct);
            var size = File.Exists(path) ? new FileInfo(path).Length : 0;
            await _workspace.RecordBackupAsync(path, size, "Manual", DateTimeOffset.UtcNow, ct);
            await _workspace.LogActivityAsync("Backup", $"Sao lưu thủ công ({size / 1024.0:0.#} KB)", path, DateTimeOffset.UtcNow, ct);
            await ReloadAllCollectionsAsync(ct);
            StatusText = $"Đã sao lưu DB tới {path}.";
        });
    }

    public async Task RunHealthCheckAsync(CancellationToken ct = default)
    {
        await RunOperationAsync("Đang kiểm tra sức khỏe DB & môi trường Office…", async () =>
        {
            var report = await _healthChecker.CheckAsync(ct);
            HealthReportText =
                $"Schema v{report.SchemaVersion} · Integrity: {report.IntegrityCheck} · FK lỗi: {report.ForeignKeyViolations.Count}\n"
                + $"QPN: {report.QpnCount:N0} · File index: {report.FileIndexCount:N0} ({report.AvailableFileCount:N0} khả dụng)\n"
                + $"Watch folders: {report.WatchFolderCount} ({report.EnabledWatchFolderCount} bật, {report.MissingWatchFolderCount} mất đường dẫn)\n"
                + $"Orphan links: {report.OrphanLinkCount} · Orphan candidates: {report.OrphanCandidateCount}\n"
                + $"Backup gần nhất: {report.LastBackupPath ?? "<chưa có>"}";

            var office = await _officeProbe.ProbeAsync(ct);
            OfficeProbeText =
                $"Office: {office.OfficeVersion ?? "Chưa phát hiện"} ({(office.Is64BitOffice ? "x64" : "x86/unknown")})\n"
                + $"PowerPoint COM: {(office.PowerPointAvailable ? "Sẵn sàng" : "Không có")} · Excel COM: {(office.ExcelAvailable ? "Sẵn sàng" : "Không có")} · WebView2: {(office.WebView2Available ? "Sẵn sàng" : "Không có")}"
                + (office.Problems.Count > 0 ? "\nLưu ý: " + string.Join("; ", office.Problems) : string.Empty);

            StatusText = "Đã hoàn tất kiểm tra hệ thống.";
        });
    }

    public void OpenInShell(string? path, bool revealInFolder = false)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            if (revealInFolder)
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
            else
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Không mở được đường dẫn: {ex.Message}";
        }
    }

    public void CopyPathToClipboard(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        Clipboard.SetText(path);
        StatusText = $"Đã sao chép đường dẫn: {path}";
    }

    public void Dispose() => StopWatchers();

    private void StopWatchers()
    {
        foreach (var w in _activeWatchers)
        {
            w.Dispose();
        }

        _activeWatchers.Clear();
        IsWatching = false;
    }

    private async Task RunOperationAsync(string status, Func<Task> action)
    {
        if (IsLoading)
        {
            StatusText = "Đang có thao tác khác chạy. Vui lòng đợi hoàn tất.";
            return;
        }

        IsLoading = true;
        StatusText = status;
        try
        {
            await EnsureReadyAsync();
            await action();
        }
        catch (Exception ex)
        {
            StatusText = $"Thao tác thất bại: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    private bool MatchesSearch(object item)
    {
        if (item is not QpnRowViewModel row || string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var q = SearchText.Trim();
        return row.Code.Contains(q, StringComparison.OrdinalIgnoreCase)
            || row.StatusLabel.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || row.CompletenessLabel.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || (row.Model?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
            || (row.Customer?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
            || (row.Defect?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);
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
        OnPropertyChanged(nameof(Months));
        OnPropertyChanged(nameof(InProgressCount));
        OnPropertyChanged(nameof(MissingQpnOnly));
        OnPropertyChanged(nameof(CompletenessPercent));
        OnPropertyChanged(nameof(CompleteArc));
        OnPropertyChanged(nameof(PartialArc));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(CompleteCount));
        OnPropertyChanged(nameof(MissingDocumentCount));
        OnPropertyChanged(nameof(MissingCountermeasureCount));
        OnPropertyChanged(nameof(OverdueCount));
        OnPropertyChanged(nameof(DueSoonCount));
        OnPropertyChanged(nameof(ClosedCount));
        OnPropertyChanged(nameof(HasRecords));
        OnPropertyChanged(nameof(FilterSummary));
    }

    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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

public sealed record NavigationItemViewModel(ScreenKey Key, string Label, string IconGlyph, string Description);

public sealed record QpnRowViewModel(
    long Id,
    string Code,
    QpnWorkflowStatus Status,
    string StatusLabel,
    DocumentCompleteness Completeness,
    string CompletenessLabel,
    string CompletenessKey,
    string DeadlineText,
    string DeadlineKey,
    int QpnDocumentCount,
    int CountermeasureDocumentCount,
    int DocumentCount,
    string? Note,
    bool IsPinned,
    bool IsArchived,
    string? Model,
    string? PartNumber,
    string? Customer,
    string? Process,
    DateOnly? OccurredOn,
    string? Defect,
    int? Quantity,
    string? Cause,
    string? Improvement)
{
    public static QpnRowViewModel FromOverview(QpnOverviewItem item, DateTimeOffset now)
    {
        var deadlineState = item.ComputeDeadlineState(now);
        var deadlineText = item.NextDueAt is null
            ? "Chưa đặt"
            : $"{item.NextDueAt.Value.LocalDateTime:dd/MM/yyyy} ({DeadlineLabel(deadlineState)})";

        return new QpnRowViewModel(
            item.Id,
            item.Code,
            item.Status,
            WorkflowLabel(item.Status),
            item.Completeness,
            CompletenessText(item.Completeness),
            item.Completeness.ToString(),
            deadlineText,
            deadlineState.ToString(),
            item.QpnDocumentCount,
            item.CountermeasureDocumentCount,
            item.TotalDocumentCount,
            item.Note,
            item.IsPinned,
            item.IsArchived,
            item.Model,
            item.PartNumber,
            item.Customer,
            item.Process,
            item.OccurredOn,
            item.Defect,
            item.Quantity,
            item.Cause,
            item.Improvement);
    }

    public static string WorkflowLabel(QpnWorkflowStatus status) => status switch
    {
        QpnWorkflowStatus.New => "Mới",
        QpnWorkflowStatus.InProgress => "Đang xử lý",
        QpnWorkflowStatus.AwaitingCountermeasure => "Chờ đối sách",
        QpnWorkflowStatus.UnderReview => "Đang đánh giá",
        QpnWorkflowStatus.Closed => "Đã đóng",
        QpnWorkflowStatus.Cancelled => "Đã hủy",
        _ => status.ToString(),
    };

    public static string CompletenessText(DocumentCompleteness c) => c switch
    {
        DocumentCompleteness.Complete => "Đủ tài liệu",
        DocumentCompleteness.MissingQpnDocument => "Thiếu tài liệu QPN",
        DocumentCompleteness.MissingCountermeasure => "Thiếu đối sách",
        DocumentCompleteness.MissingAll => "Thiếu cả hai",
        _ => "Chưa xác định",
    };

    public static string DeadlineLabel(DeadlineState s) => s switch
    {
        DeadlineState.OnTrack => "Đúng hạn",
        DeadlineState.DueSoon => "Sắp đến hạn",
        DeadlineState.Overdue => "Quá hạn",
        DeadlineState.Completed => "Hoàn tất",
        _ => "Chưa đặt",
    };
}

public sealed class QpnDetailEditorViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public QpnWorkflowStatus Status { get; set; } = QpnWorkflowStatus.New;
    public string? Model { get; set; }
    public string? PartNumber { get; set; }
    public string? Customer { get; set; }
    public string? Process { get; set; }
    public string? OccurredOnText { get; set; }
    public string? Defect { get; set; }
    public string? QuantityText { get; set; }
    public string? Cause { get; set; }
    public string? Improvement { get; set; }
    public string? Note { get; set; }
    public bool IsPinned { get; set; }
    public bool IsArchived { get; set; }

    public static QpnDetailEditorViewModel FromRow(QpnRowViewModel row) => new()
    {
        Status = row.Status,
        Model = row.Model,
        PartNumber = row.PartNumber,
        Customer = row.Customer,
        Process = row.Process,
        OccurredOnText = row.OccurredOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        Defect = row.Defect,
        QuantityText = row.Quantity?.ToString(CultureInfo.InvariantCulture),
        Cause = row.Cause,
        Improvement = row.Improvement,
        Note = row.Note,
        IsPinned = row.IsPinned,
        IsArchived = row.IsArchived,
    };

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed record FileRowViewModel(long Id, string FileName, string Path, string Extension, long SizeBytes, bool IsAvailable)
{
    public string SizeText => SizeBytes switch
    {
        < 1024 => $"{SizeBytes} B",
        < 1024 * 1024 => $"{SizeBytes / 1024.0:0.#} KB",
        _ => $"{SizeBytes / (1024.0 * 1024):0.#} MB",
    };

    public string Availability => IsAvailable ? "Có sẵn" : "Không đọc được";
}
