using System.Diagnostics;
using QpnManager.Application.Abstractions;

namespace QpnManager.Application.Scanning;

/// <summary>
/// Recursive, incremental scanner that reconciles <c>file_index</c> with a folder (M04, FR-401/402/403/405/408).
/// </summary>
/// <remarks>
/// <para>Read-only towards documents: it enumerates names, reads size/last-write time and hashes content;
/// it never opens a document for writing, never renames and never deletes a source file.</para>
/// <para>Incremental: a row whose size and last-write time are unchanged is only touched
/// (<c>last_seen_at</c>), so a warm scan of a large folder performs no content reads.</para>
/// <para>Rename detection: a new path whose content hash and size equal a row that disappeared is the
/// same document, so the row keeps its id (and therefore its links, versions and history).</para>
/// <para>All changes are collected first and written through a single
/// <see cref="IFileIndexStore.ApplyAsync"/> call, which keeps a full scan to one transaction.</para>
/// </remarks>
public sealed class FolderIndexer
{
    /// <summary>
    /// A file whose stamp moves while it is hashed is re-hashed once; if it moves again it is
    /// genuinely being written and the next pass picks it up. No waiting: a cold pass over a large
    /// folder must not sleep per file.
    /// </summary>
    private const int HashAttempts = 2;

    private readonly IFileIndexStore _store;
    private readonly IFileSource _source;
    private readonly IClock _clock;
    private readonly ScanOptions _defaults;

    public FolderIndexer(IFileIndexStore store, IFileSource source, IClock? clock = null, ScanOptions? options = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _clock = clock ?? SystemClock.Instance;
        _defaults = options ?? new ScanOptions();
    }

    public async Task<ScanSummary> ScanAsync(string rootPath, ScanOptions? options = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        options ??= _defaults;

        var started = Stopwatch.GetTimestamp();
        var root = PathSemantics.Normalize(rootPath);

        // An unplugged drive or a deleted folder is normal: report it, never throw (offline-first ENV-03).
        if (!Directory.Exists(root))
        {
            return ScanSummary.MissingRoot(root, Stopwatch.GetElapsedTime(started));
        }

        var indexed = await _store.ListUnderRootAsync(root, options.Recursive, ct);

        var found = new Dictionary<string, FileStamp>(PathSemantics.Comparer);
        var temporary = 0;
        try
        {
            foreach (var path in _source.EnumerateFiles(root, options.Recursive))
            {
                ct.ThrowIfCancellationRequested();

                if (_source.IsExcluded(path))
                {
                    temporary++;
                    continue;
                }

                var stamp = _source.TryReadStamp(path);
                if (stamp is null)
                {
                    // Vanished between enumeration and stat: it is not on disk, so it is not indexed.
                    continue;
                }

                found[path] = stamp.Value;
            }
        }
        catch (DirectoryNotFoundException)
        {
            return ScanSummary.MissingRoot(root, Stopwatch.GetElapsedTime(started));
        }
        catch (UnauthorizedAccessException)
        {
            // A protected subfolder is skipped; files already found are still indexed.
        }

        var indexedByPath = new Dictionary<string, IndexedFile>(PathSemantics.Comparer);
        foreach (var file in indexed)
        {
            indexedByPath[file.Path] = file;
        }

        // Rows that were available but are no longer on disk: either renamed or deleted.
        var missing = indexed
            .Where(f => f.IsAvailable && !found.ContainsKey(f.Path))
            .OrderBy(f => f.Path, StringComparer.Ordinal)
            .ToList();

        var stillUnavailable = missing.ToDictionary(f => f.Id);

        // Content hash + size identify a document across a rename; the queue keeps matching deterministic.
        var renamePool = missing
            .Where(f => f.Sha256 is not null)
            .GroupBy(f => (Sha256: f.Sha256!, f.SizeBytes))
            .ToDictionary(
                g => g.Key,
                g => new Queue<IndexedFile>(g.OrderBy(f => f.Path, StringComparer.Ordinal)));

        var changes = new List<FileIndexChange>(found.Count);
        int added = 0, updated = 0, renamed = 0, unchanged = 0, unstable = 0, locked = 0;

        // Ordinal order keeps output and rename pairing stable across runs and operating systems.
        foreach (var path in found.Keys.OrderBy(p => p, StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();

            var stamp = found[path];
            var fileName = Path.GetFileName(path);
            var extension = Path.GetExtension(fileName);

            if (indexedByPath.TryGetValue(path, out var existing))
            {
                var unchangedFingerprint =
                    existing.IsAvailable &&
                    existing.Sha256 is not null &&
                    existing.SizeBytes == stamp.SizeBytes &&
                    existing.ModifiedAt == stamp.ModifiedAt;

                if (unchangedFingerprint)
                {
                    changes.Add(FileIndexChange.Touch(existing));
                    unchanged++;
                    continue;
                }

                var probe = await ProbeAsync(path, stamp, ct);
                switch (probe.Kind)
                {
                    case HashProbeKind.Unstable:
                    case HashProbeKind.Vanished:
                        // Written while we were hashing: keep the old row, a later pass will catch up.
                        unstable++;
                        continue;
                    case HashProbeKind.Locked:
                        changes.Add(FileIndexChange.MarkUnavailable(existing));
                        locked++;
                        continue;
                }

                changes.Add(FileIndexChange.Update(
                    existing.Id,
                    new FileIndexEntry(path, fileName, extension, probe.Stamp.SizeBytes, probe.Stamp.ModifiedAt, probe.Hash, true)));
                updated++;
                continue;
            }

            // New path. Skip files that are still being written (copy in progress, browser download).
            if (options.MinimumFileAge > TimeSpan.Zero && _clock.UtcNow - stamp.ModifiedAt < options.MinimumFileAge)
            {
                unstable++;
                continue;
            }

            var newProbe = await ProbeAsync(path, stamp, ct);
            switch (newProbe.Kind)
            {
                case HashProbeKind.Unstable:
                case HashProbeKind.Vanished:
                    unstable++;
                    continue;
                case HashProbeKind.Locked:
                    changes.Add(FileIndexChange.Add(new FileIndexEntry(path, fileName, extension, newProbe.Stamp.SizeBytes, newProbe.Stamp.ModifiedAt, null, false)));
                    locked++;
                    continue;
            }

            if (options.DetectRenames && renamePool.TryGetValue((newProbe.Hash!, newProbe.Stamp.SizeBytes), out var queue) && queue.Count > 0)
            {
                var previous = queue.Dequeue();
                stillUnavailable.Remove(previous.Id);
                changes.Add(FileIndexChange.Update(
                    previous.Id,
                    new FileIndexEntry(path, fileName, extension, newProbe.Stamp.SizeBytes, newProbe.Stamp.ModifiedAt, newProbe.Hash, true)));
                renamed++;
                continue;
            }

            changes.Add(FileIndexChange.Add(
                new FileIndexEntry(path, fileName, extension, newProbe.Stamp.SizeBytes, newProbe.Stamp.ModifiedAt, newProbe.Hash, true)));
            added++;
        }

        foreach (var gone in stillUnavailable.Values.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            changes.Add(FileIndexChange.MarkUnavailable(gone));
        }

        if (changes.Count > 0)
        {
            await _store.ApplyAsync(changes, _clock.UtcNow, ct);
        }

        return new ScanSummary(
            root,
            RootMissing: false,
            Discovered: found.Count,
            Added: added,
            Updated: updated,
            Renamed: renamed,
            Unchanged: unchanged,
            MarkedUnavailable: stillUnavailable.Count,
            TemporarySkipped: temporary,
            Unstable: unstable,
            Locked: locked,
            Duration: Stopwatch.GetElapsedTime(started));
    }

    /// <summary>
    /// Hashes a file and re-reads its stamp afterwards. If the file changed while it was being hashed
    /// (a copy still running), the hash is discarded and retried a couple of times; a file that keeps
    /// changing is left for the next pass instead of entering the index with a partial fingerprint.
    /// </summary>
    private async Task<HashProbe> ProbeAsync(string path, FileStamp stamp, CancellationToken ct)
    {
        for (var attempt = 0; attempt < HashAttempts; attempt++)
        {
            var hash = await _source.TryComputeSha256Async(path, ct);
            var after = _source.TryReadStamp(path);

            if (after is null)
            {
                return HashProbe.Vanished(stamp);
            }

            if (after.Value.SizeBytes == stamp.SizeBytes && after.Value.ModifiedAt == stamp.ModifiedAt)
            {
                return hash is null ? HashProbe.Locked(stamp) : HashProbe.Hashed(stamp, hash);
            }

            stamp = after.Value;
        }

        return HashProbe.Unstable(stamp);
    }

    private sealed record HashProbe(HashProbeKind Kind, FileStamp Stamp, string? Hash)
    {
        public static HashProbe Hashed(FileStamp stamp, string hash) => new(HashProbeKind.Hashed, stamp, hash);

        public static HashProbe Locked(FileStamp stamp) => new(HashProbeKind.Locked, stamp, null);

        public static HashProbe Unstable(FileStamp stamp) => new(HashProbeKind.Unstable, stamp, null);

        public static HashProbe Vanished(FileStamp stamp) => new(HashProbeKind.Vanished, stamp, null);
    }

    private enum HashProbeKind
    {
        Hashed,
        Locked,
        Unstable,
        Vanished,
    }
}
