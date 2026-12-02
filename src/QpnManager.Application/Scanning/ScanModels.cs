namespace QpnManager.Application.Scanning;

/// <summary>Size and last-write time of a file, the cheap part of a fingerprint (FR-402).</summary>
public readonly record struct FileStamp(long SizeBytes, DateTimeOffset ModifiedAt);

/// <summary>A file to be inserted or updated in <c>file_index</c>.</summary>
public sealed record FileIndexEntry(
    string Path,
    string FileName,
    string Extension,
    long SizeBytes,
    DateTimeOffset? ModifiedAt,
    string? Sha256,
    bool IsAvailable);

/// <summary>A row already stored in <c>file_index</c>.</summary>
public sealed record IndexedFile(
    long Id,
    string Path,
    string FileName,
    string Extension,
    long SizeBytes,
    DateTimeOffset? ModifiedAt,
    string? Sha256,
    bool IsAvailable);

public enum FileIndexChangeKind
{
    /// <summary>New path; insert a row.</summary>
    Add = 0,

    /// <summary>Same row, new content and/or new path (also used for rename detection, FR-405).</summary>
    Update = 1,

    /// <summary>Unchanged file: refresh <c>last_seen_at</c> and mark it available again.</summary>
    Touch = 2,

    /// <summary>Path no longer exists: keep the row for history, flag it unavailable (FR-408).</summary>
    MarkUnavailable = 3,
}

/// <summary>One row-level operation produced by a scan and applied in a single transaction.</summary>
public sealed record FileIndexChange(FileIndexChangeKind Kind, long Id, FileIndexEntry Entry)
{
    public static FileIndexChange Add(FileIndexEntry entry) => new(FileIndexChangeKind.Add, 0, entry);

    public static FileIndexChange Update(long id, FileIndexEntry entry) => new(FileIndexChangeKind.Update, id, entry);

    public static FileIndexChange Touch(IndexedFile file) => new(FileIndexChangeKind.Touch, file.Id, Keep(file, isAvailable: true));

    public static FileIndexChange MarkUnavailable(IndexedFile file) => new(FileIndexChangeKind.MarkUnavailable, file.Id, Keep(file, isAvailable: false));

    private static FileIndexEntry Keep(IndexedFile file, bool isAvailable)
        => new(file.Path, file.FileName, file.Extension, file.SizeBytes, file.ModifiedAt, file.Sha256, isAvailable);
}

/// <summary>Scan behaviour. Defaults are safe for a live folder that other programs are writing to.</summary>
public sealed record ScanOptions
{
    public bool Recursive { get; init; } = true;

    /// <summary>
    /// Files modified more recently than this are not indexed yet: a file still being copied or
    /// downloaded must not enter the index (mandatory safety scenario). Set to zero only in tests
    /// or when the folder is known to be idle.
    /// </summary>
    public TimeSpan MinimumFileAge { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Match a new path with a disappeared row by content hash (FR-405).</summary>
    public bool DetectRenames { get; init; } = true;

    /// <summary>Convenience for tests and one-shot imports of frozen folders.</summary>
    public static ScanOptions Immediate { get; } = new() { MinimumFileAge = TimeSpan.Zero };
}

/// <summary>Result of one folder scan. Counts add up to the files discovered in this pass.</summary>
public sealed record ScanSummary(
    string RootPath,
    bool RootMissing,
    int Discovered,
    int Added,
    int Updated,
    int Renamed,
    int Unchanged,
    int MarkedUnavailable,
    int TemporarySkipped,
    int Unstable,
    int Locked,
    TimeSpan Duration)
{
    /// <summary>Rows this pass changed in the database.</summary>
    public int ChangedCount => Added + Updated + Renamed + MarkedUnavailable;

    public static ScanSummary MissingRoot(string rootPath, TimeSpan duration)
        => new(rootPath, true, 0, 0, 0, 0, 0, 0, 0, 0, 0, duration);
}

/// <summary>Windows path semantics (case-insensitive, trimmed) or POSIX ones on the test host.</summary>
public static class PathSemantics
{
    public static StringComparer Comparer { get; } =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static string Normalize(string path)
        => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
