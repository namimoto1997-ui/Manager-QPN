using Microsoft.Data.Sqlite;
using QpnManager.Application.Abstractions;
using QpnManager.Application.Matching;
using QpnManager.Application.Scanning;
using QpnManager.Domain.Qpn;
using QpnManager.Infrastructure.Files;
using QpnManager.Infrastructure.Matching;
using QpnManager.Infrastructure.Scanning;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Tests.Infrastructure.Scanning;

/// <summary>
/// Temp-folder harness for the scanner: real SQLite database, real file system, database kept
/// outside the scanned folder so watch events cannot be caused by the index itself.
/// </summary>
internal sealed class ScanTestHarness : IDisposable
{
    private readonly SqliteMatchingIndexStore _matchingStore;

    public ScanTestHarness(TimeSpan? minimumFileAge = null)
    {
        MinimumFileAge = minimumFileAge ?? TimeSpan.Zero;
        Root = Path.Combine(Path.GetTempPath(), "qpn-scan-tests", Guid.NewGuid().ToString("N"));
        DocsPath = Path.Combine(Root, "docs");
        Directory.CreateDirectory(DocsPath);

        Factory = new SqliteConnectionFactory(Path.Combine(Root, "db", "qpn-test.db"));
        QpnRepository = new SqliteQpnRepository(Factory);
        QpnRepository.EnsureSchemaAsync().GetAwaiter().GetResult();

        FileIndex = new SqliteFileIndexStore(Factory);
        WatchFolders = new SqliteWatchFolderStore(Factory);
        Source = new CountingFileSource(new LocalFileSource());
        Indexer = new FolderIndexer(FileIndex, Source, options: new ScanOptions { MinimumFileAge = MinimumFileAge });
        _matchingStore = new SqliteMatchingIndexStore(Factory);
    }

    public string Root { get; }

    public string DocsPath { get; }

    public TimeSpan MinimumFileAge { get; }

    public SqliteConnectionFactory Factory { get; }

    public SqliteQpnRepository QpnRepository { get; }

    public SqliteFileIndexStore FileIndex { get; }

    public SqliteMatchingIndexStore MatchingStore => _matchingStore;

    public SqliteWatchFolderStore WatchFolders { get; }

    public CountingFileSource Source { get; }

    public FolderIndexer Indexer { get; }


    public string Write(string relativePath, string content)
    {
        var path = Path.Combine(DocsPath, relativePath);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, content);
        return path;
    }

    public Task<ScanSummary> ScanAsync()
        => Indexer.ScanAsync(DocsPath, new ScanOptions { MinimumFileAge = MinimumFileAge });

    public Task<ScanSummary> ScanAsync(ScanOptions options)
        => Indexer.ScanAsync(DocsPath, options);

    public Task<ScanSummary> ScanAsync(bool recursive)
        => Indexer.ScanAsync(DocsPath, new ScanOptions { MinimumFileAge = MinimumFileAge, Recursive = recursive });

    public async Task<IReadOnlyList<IndexedFile>> RowsAsync()
        => await FileIndex.ListUnderRootAsync(DocsPath, recursive: true);

    public async Task<IReadOnlyList<IndexedFile>> RowsUnderRootAsync(string rootPath)
        => await FileIndex.ListUnderRootAsync(rootPath, recursive: true);

    /// <summary>The service facade the UI uses: recursive scan over every enabled watch folder.</summary>
    public ScanService CreateScanService()
        => new(FileIndex, Source, WatchFolders, options: new ScanOptions { MinimumFileAge = MinimumFileAge });

    public async Task<IndexedFile?> RowAsync(string path)
        => (await RowsAsync()).FirstOrDefault(r => r.Path == path);

    public async Task<IReadOnlyList<QpnRecord>> ImportQpnAsync(params string[] codes)
    {
        var batch = await QpnRepository.StartImportBatchAsync("scan-test", DateTimeOffset.UtcNow);
        var records = new List<QpnRecord>(codes.Length);
        foreach (var code in codes)
        {
            await QpnRepository.AddQpnAsync(QpnIdentifier.Parse(code), batch, DateTimeOffset.UtcNow);
            records.Add((await QpnRepository.FindAsync(code))!);
        }

        return records;
    }

    public MatchingIndexService CreateMatchingService() => new(QpnRepository, FileIndex, _matchingStore);

    /// <summary>Rows of <c>qpn_file_links</c> as (qpn code, file name, is_confirmed).</summary>
    public async Task<IReadOnlyList<(string QpnCode, string FileName, bool Confirmed)>> LinksAsync()
    {
        await using var connection = await Factory.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT q.code, f.file_name, l.is_confirmed
              FROM qpn_file_links l
              JOIN qpn_records q ON q.id = l.qpn_id
              JOIN file_index f ON f.id = l.file_index_id
             ORDER BY q.code, f.file_name;
            """;

        var links = new List<(string, string, bool)>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            links.Add((reader.GetString(0), reader.GetString(1), reader.GetInt64(2) != 0));
        }

        return links;
    }

    public async Task<int> CandidateCountAsync()
    {
        await using var connection = await Factory.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM matching_candidates;";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = await Factory.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Temp cleanup must never fail a test run.
        }
    }
}

/// <summary>Counts content reads so "unchanged files are not re-fingerprinted" can be asserted.</summary>
internal sealed class CountingFileSource : IFileSource
{
    private readonly IFileSource _inner;

    public CountingFileSource(IFileSource inner) => _inner = inner;

    public int HashCalls { get; private set; }

    public IEnumerable<string> EnumerateFiles(string rootPath, bool recursive) => _inner.EnumerateFiles(rootPath, recursive);

    public bool IsExcluded(string path) => _inner.IsExcluded(path);

    public FileStamp? TryReadStamp(string path) => _inner.TryReadStamp(path);

    public Task<string?> TryComputeSha256Async(string path, CancellationToken ct = default)
    {
        HashCalls++;
        return _inner.TryComputeSha256Async(path, ct);
    }
}

/// <summary>Scripted file source for behaviour the real disk cannot produce on demand.</summary>
internal sealed class StubFileSource : IFileSource
{
    private readonly Dictionary<string, int> _reads = new(StringComparer.Ordinal);

    public List<string> Files { get; } = [];

    public Dictionary<string, FileStamp> Stamps { get; } = new(StringComparer.Ordinal);

    /// <summary>Simulates a file locked by another program.</summary>
    public bool HashFails { get; set; }

    /// <summary>Growth applied from the second stamp read on, i.e. a file still being copied.</summary>
    public long SizeGrowthOnRecheck { get; set; }

    public IEnumerable<string> EnumerateFiles(string rootPath, bool recursive) => Files;

    public bool IsExcluded(string path) => false;

    public FileStamp? TryReadStamp(string path)
    {
        if (!Stamps.TryGetValue(path, out var stamp))
        {
            return null;
        }

        var reads = _reads.TryGetValue(path, out var count) ? count : 0;
        _reads[path] = reads + 1;

        // A file still being copied keeps growing on every re-read, so it never looks stable.
        return reads == 0 ? stamp : stamp with { SizeBytes = stamp.SizeBytes + (SizeGrowthOnRecheck * reads) };
    }

    public Task<string?> TryComputeSha256Async(string path, CancellationToken ct = default)
        => Task.FromResult(HashFails ? null : new string('a', 64));
}

/// <summary>Transaction-free index store for the scripted-source tests.</summary>
internal sealed class InMemoryFileIndexStore : IFileIndexStore
{
    private readonly List<IndexedFile> _rows = [];
    private long _nextId = 1;

    public IReadOnlyList<IndexedFile> Rows => _rows;

    public Task<IReadOnlyList<IndexedFile>> ListUnderRootAsync(string rootPath, bool recursive, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<IndexedFile>>(_rows.ToList());

    public Task<IReadOnlyList<IndexedFile>> ListAvailableAsync(int limit, int offset, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<IndexedFile>>(_rows.Where(r => r.IsAvailable).Skip(offset).Take(limit).ToList());

    public Task ApplyAsync(IReadOnlyList<FileIndexChange> changes, DateTimeOffset seenAt, CancellationToken ct = default)
    {
        foreach (var change in changes)
        {
            var entry = change.Entry;
            var existingIndex = change.Id == 0 ? -1 : _rows.FindIndex(r => r.Id == change.Id);

            switch (change.Kind)
            {
                case FileIndexChangeKind.Add:
                    _rows.Add(new IndexedFile(_nextId++, entry.Path, entry.FileName, entry.Extension, entry.SizeBytes, entry.ModifiedAt, entry.Sha256, entry.IsAvailable));
                    break;

                case FileIndexChangeKind.Update:
                    _rows[existingIndex] = new IndexedFile(change.Id, entry.Path, entry.FileName, entry.Extension, entry.SizeBytes, entry.ModifiedAt, entry.Sha256, entry.IsAvailable);
                    break;

                case FileIndexChangeKind.Touch:
                    _rows[existingIndex] = _rows[existingIndex] with { IsAvailable = true };
                    break;

                case FileIndexChangeKind.MarkUnavailable:
                    _rows[existingIndex] = _rows[existingIndex] with { IsAvailable = false };
                    break;
            }
        }

        return Task.CompletedTask;
    }
}
