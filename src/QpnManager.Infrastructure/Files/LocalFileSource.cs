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

    /// <summary>
    /// Size and last-write time without opening the file. This is the hot path of a warm scan (100k files),
    /// so it deliberately does not probe availability: <c>stat</c> is enough and cannot block on a lock.
    /// </summary>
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
        // Asked before reading any content: FileAvailabilityProbe is the single place that decides
        // readable / locked / missing / no-permission, so a document open in Office is recorded as
        // unavailable instead of disappearing from the index.
        if (!FileAvailabilityProbe.Probe(path).IsAvailable)
        {
            return null;
        }

        try
        {
            return await FileFingerprint.ComputeSha256Async(path, ct);
        }
        catch (IOException)
        {
            // Locked between the probe and the read, or vanished mid-read.
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

}
