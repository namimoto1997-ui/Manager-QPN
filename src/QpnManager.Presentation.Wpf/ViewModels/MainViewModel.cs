using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using QpnManager.Application.Abstractions;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Presentation.Wpf.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IQpnRepository _repository;
    private bool _schemaReady;
    private string _searchText = string.Empty;
    private string _statusText = "Sẵn sàng";
    private string? _selectedScreen = "Dashboard";
    private string? _selectedCode;

    public MainViewModel()
        : this(CreateDefaultRepository())
    {
    }

    public MainViewModel(IQpnRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        NavigationItems =
        [
            "Dashboard", "Danh sách QPN hằng ngày", "Quản lý QPN", "Quản lý đối sách",
            "Ghép tài liệu", "Xem tài liệu", "Tìm kiếm toàn cục", "Trung tâm deadline",
            "Lịch sử phiên bản", "Trợ lý AI", "Cơ sở tri thức", "Báo cáo",
            "Nhật ký hoạt động", "Giám sát thư mục", "Cài đặt",
        ];
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<string> NavigationItems { get; }

    public ObservableCollection<QpnRowViewModel> Records { get; } = [];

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
        set => Set(ref _searchText, value);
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
            Records.Clear();
            foreach (var record in page)
            {
                Records.Add(new QpnRowViewModel(record.Code, record.Status.ToString(), record.Completeness.ToString(), "—", 0));
            }

            StatusText = $"{Records.Count} QPN đang hiển thị · {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex)
        {
            StatusText = $"Không tải được dữ liệu: {ex.Message}";
        }
    }

    private static IQpnRepository CreateDefaultRepository()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "data");
        var factory = new SqliteConnectionFactory(Path.Combine(root, "qpn.db"));
        return new SqliteQpnRepository(factory);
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
