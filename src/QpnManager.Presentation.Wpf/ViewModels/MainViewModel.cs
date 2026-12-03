using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using QpnManager.Application.Abstractions;
using QpnManager.Application.Import;
using QpnManager.Application.Scanning;
using QpnManager.Infrastructure.Files;
using QpnManager.Infrastructure.Import;
using QpnManager.Infrastructure.Scanning;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Presentation.Wpf.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IQpnRepository _repository;
    private readonly IFileIndexStore? _fileIndex;
    private readonly FolderIndexer? _indexer;
    private readonly QpnImportService _importService;
    private readonly ICodeSourceReader _reader;
    private bool _schemaReady;
    private string _searchText = string.Empty;
    private string _statusText = "Sẵn sàng";
    private string? _selectedScreen = "Dashboard";
    private string? _selectedCode;

    public MainViewModel()
    {
        var factory = new SqliteConnectionFactory(
            Path.Combine(AppContext.BaseDirectory, "data", "qpn.db"));

        _repository = new SqliteQpnRepository(factory);
        _fileIndex = new SqliteFileIndexStore(factory);
        _indexer = new FolderIndexer(_fileIndex, new LocalFileSource());
        _importService = new QpnImportService(_repository);
        _reader = new ExcelCodeSourceReader();

        NavigationItems =
        [
            "Dashboard", "Danh sách QPN hằng ngày", "Quản lý QPN", "Quản lý đối sách",
            "Ghép tài liệu", "Xem tài liệu", "Tìm kiếm toàn cục", "Trung tâm deadline",
            "Lịch sử phiên bản", "Trợ lý AI", "Cơ sở tri thức", "Báo cáo",
            "Nhật ký hoạt động", "Giám sát thư mục", "Cài đặt",
        ];
    }

    public MainViewModel(IQpnRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _importService = new QpnImportService(_repository);
        _reader = new ExcelCodeSourceReader();
        NavigationItems = [];
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<string> NavigationItems { get; }

    public ObservableCollection<QpnRowViewModel> Records { get; } = [];

    public ObservableCollection<FileRowViewModel> Documents { get; } = [];

    public string Title => SelectedScreen is null ? "QPN Manager" : $"QPN Manager — {SelectedScreen}";

    public string VersionText => "v1.0.0-dev · portable";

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
                _ = LoadAsync();
            }
        }
    }

    public string? SelectedScreen
    {
        get => _selectedScreen;
        set
        {
            if (Set(ref _selectedScreen, value))
            {
                OnPropertyChanged(nameof(Title));
            }
        }
    }

    public string? SelectedCode
    {
        get => _selectedCode;
        set => Set(ref _selectedCode, value);
    }

    public async Task LoadAsync()
    {
        try
        {
            // Schema creation is I/O. Await it here instead of blocking the constructor:
            // a .GetAwaiter().GetResult() on the UI thread can deadlock against the dispatcher context.
            if (!_schemaReady)
            {
                await _repository.EnsureSchemaAsync();
                _schemaReady = true;
            }

            var page = await _repository.ListAsync(200, 0);
            var filter = SearchText.Trim();
            if (filter.Length > 0)
            {
                page = page.Where(r => r.Code.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            Records.Clear();
            foreach (var record in page)
            {
                Records.Add(new QpnRowViewModel(record.Code, record.Status.ToString(), record.Completeness.ToString(), "—", 0));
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

            StatusText = $"{Records.Count} QPN · {Documents.Count} tài liệu · {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusText = $"Không tải được dữ liệu: {ex.Message}";
        }
    }

    public async Task ScanFolderAsync(string folderPath, CancellationToken ct = default)
    {
        if (_indexer is null)
        {
            StatusText = "Quét thư mục chưa được cấu hình.";
            return;
        }

        try
        {
            StatusText = $"Đang quét {folderPath}...";
            var summary = await _indexer.ScanAsync(folderPath, new ScanOptions(), ct);
            await LoadAsync();
            StatusText = summary.RootMissing
                ? $"Không tìm thấy thư mục: {folderPath}"
                : $"Đã quét {summary.Discovered} file · thêm {summary.Added} · cập nhật {summary.Updated} · không đọc được {summary.Locked} · {summary.Duration.TotalSeconds:0.0}s";
        }
        catch (Exception ex)
        {
            StatusText = $"Quét thất bại: {ex.Message}";
        }
    }

    public async Task ImportFromFileAsync(string filePath, CodeSourceOptions options, CancellationToken ct = default)
    {
        try
        {
            await using var stream = File.OpenRead(filePath);
            var rawValues = await _reader.ReadCodesAsync(stream, options, ct);
            var preview = await _importService.PreviewAsync(rawValues, Path.GetFileName(filePath), ct);

            if (!preview.HasNewCodes)
            {
                StatusText = $"Không có QPN mới: {preview.ExistingCount} đã có, {preview.DuplicateInBatchCount} trùng, {preview.InvalidCount} không hợp lệ.";
                return;
            }

            var result = await _importService.CommitAsync(preview, ct);
            await LoadAsync();
            StatusText = $"Đã nhập {result.Inserted} QPN mới · bỏ qua {result.Skipped} · không hợp lệ {result.Invalid}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Nhập thất bại: {ex.Message}";
        }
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

public sealed record QpnRowViewModel(string Code, string Status, string Completeness, string Deadline, int DocumentCount);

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
