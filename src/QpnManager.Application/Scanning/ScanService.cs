using QpnManager.Application.Abstractions;

namespace QpnManager.Application.Scanning;

/// <summary>
/// Entry point for the file engine, used by the UI and by the startup reconciliation (FR-501).
/// </summary>
public interface IScanService
{
    /// <summary>Scans every enabled folder from <c>watch_folders</c>.</summary>
    Task<IReadOnlyList<ScanSummary>> ScanAllAsync(CancellationToken ct = default);

    /// <summary>Scans one folder on demand (add-folder dialog, manual refresh).</summary>
    Task<ScanSummary> ScanFolderAsync(string rootPath, bool recursive = true, CancellationToken ct = default);
}

public sealed class ScanService : IScanService
{
    private readonly FolderIndexer _indexer;
    private readonly IWatchFolderStore _folders;
    private readonly ScanOptions _options;

    public ScanService(
        IFileIndexStore store,
        IFileSource source,
        IWatchFolderStore folders,
        IClock? clock = null,
        ScanOptions? options = null)
    {
        _folders = folders ?? throw new ArgumentNullException(nameof(folders));
        _options = options ?? new ScanOptions();
        _indexer = new FolderIndexer(store, source, clock, _options);
    }

    public async Task<IReadOnlyList<ScanSummary>> ScanAllAsync(CancellationToken ct = default)
    {
        var roots = await _folders.ListEnabledAsync(ct);
        var results = new List<ScanSummary>(roots.Count);

        foreach (var folder in roots)
        {
            ct.ThrowIfCancellationRequested();
            results.Add(await _indexer.ScanAsync(folder.Path, _options with { Recursive = folder.Recursive }, ct));
        }

        return results;
    }

    public Task<ScanSummary> ScanFolderAsync(string rootPath, bool recursive = true, CancellationToken ct = default)
        => _indexer.ScanAsync(rootPath, _options with { Recursive = recursive }, ct);
}
