namespace QpnManager.Application.Scanning;

/// <summary>
/// Persistence port for <c>file_index</c>. One scan produces a change list that the implementation
/// applies inside a single transaction, so a 100k-file pass is not 100k separate commits.
/// </summary>
public interface IFileIndexStore
{
    /// <summary>Rows whose path is inside <paramref name="rootPath"/> (available and unavailable).</summary>
    Task<IReadOnlyList<IndexedFile>> ListUnderRootAsync(string rootPath, bool recursive, CancellationToken ct = default);

    /// <summary>Available rows in id order, for the matching index pass.</summary>
    Task<IReadOnlyList<IndexedFile>> ListAvailableAsync(int limit, int offset, CancellationToken ct = default);

    Task ApplyAsync(IReadOnlyList<FileIndexChange> changes, DateTimeOffset seenAt, CancellationToken ct = default);
}

/// <summary>A folder registered for scanning (table <c>watch_folders</c>).</summary>
public sealed record WatchFolder(long Id, string Path, string Kind, bool Recursive, bool IsEnabled);

public interface IWatchFolderStore
{
    Task<IReadOnlyList<WatchFolder>> ListEnabledAsync(CancellationToken ct = default);

    Task<IReadOnlyList<WatchFolder>> ListAllAsync(CancellationToken ct = default);

    Task<long> AddAsync(string path, string kind, bool recursive, CancellationToken ct = default);

    Task SetEnabledAsync(long id, bool isEnabled, CancellationToken ct = default);

    Task RemoveAsync(long id, CancellationToken ct = default);
}
