namespace QpnManager.Infrastructure.Files;

public enum FileAvailabilityKind
{
    Available = 0,

    /// <summary>The file exists but is exclusively locked by another process (for example Office during save).</summary>
    Locked = 1,

    Missing = 2,

    NoReadPermission = 3,
}

public sealed record FileAvailability(FileAvailabilityKind Kind, long? SizeBytes, DateTimeOffset? LastWriteTimeUtc)
{
    public bool IsAvailable => Kind == FileAvailabilityKind.Available;
}

/// <summary>
/// Probes whether an indexed file can be opened read-only right now.
/// The probe never opens files for writing and never touches the Office session that may own them.
/// </summary>
public static class FileAvailabilityProbe
{
    public static FileAvailability Probe(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return new FileAvailability(FileAvailabilityKind.Missing, null, null);
            }

            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            return new FileAvailability(FileAvailabilityKind.Available, info.Length, info.LastWriteTimeUtc);
        }
        catch (UnauthorizedAccessException)
        {
            return new FileAvailability(FileAvailabilityKind.NoReadPermission, null, null);
        }
        catch (IOException)
        {
            return new FileAvailability(FileAvailabilityKind.Locked, null, null);
        }
    }
}
