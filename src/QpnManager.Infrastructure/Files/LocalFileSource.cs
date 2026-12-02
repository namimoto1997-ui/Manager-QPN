using QpnManager.Application.Scanning;

namespace QpnManager.Infrastructure.Files;

/// <summary>
/// Read-only local disk access for the scanner: enumeration, size/mtime stamps and SHA-256.
/// Files are opened shared so that a document open in Office is never blocked or closed (AGENTS.md).
/// </summary>
public sealed class LocalFileSource : IFileSource
{
    // Symlinks are never followed: a link loop would hang the scan, and a link is not a document.
    private static readonly EnumerationOptions Shallow = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false,
    };

    private static readonly EnumerationOptions Deep = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        ReturnSpecialDirectories = false,
        MatchType = MatchType.Simple,
    };

    public IEnumerable<string> EnumerateFiles(string rootPath, bool recursive)
        => Directory.EnumerateFiles(rootPath, "*", recursive ? Deep : Shallow);

    public bool IsExcluded(string path) => OfficeTempFileFilter.IsTemporary(path);

    public FileStamp? TryReadStamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return null;
            }

            return new FileStamp(info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero));
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async Task<string?> TryComputeSha256Async(string path, CancellationToken ct = default)
    {
        try
        {
            return await FileFingerprint.ComputeSha256Async(path, ct);
        }
        catch (IOException)
        {
            // Locked by another program or vanished mid-read: the row is recorded as unavailable.
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

}
