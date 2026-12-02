namespace QpnManager.Application.Scanning;

/// <summary>
/// Read-only view of the file system used by the indexer (port).
/// Implemented by <c>LocalFileSource</c>; tests substitute counting/stub sources.
/// </summary>
public interface IFileSource
{
    /// <summary>Enumerates files below <paramref name="rootPath"/>; must never modify anything.</summary>
    IEnumerable<string> EnumerateFiles(string rootPath, bool recursive);

    /// <summary>True for Office lock files and partially written downloads (FR-403).</summary>
    bool IsExcluded(string path);

    /// <summary>Size and last-write time, or <c>null</c> when the file vanished or cannot be read.</summary>
    FileStamp? TryReadStamp(string path);

    /// <summary>SHA-256 of the content, or <c>null</c> when the file is locked or unreadable (FR-404).</summary>
    Task<string?> TryComputeSha256Async(string path, CancellationToken ct = default);
}
