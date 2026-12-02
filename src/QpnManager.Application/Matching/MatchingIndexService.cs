using QpnManager.Application.Abstractions;
using QpnManager.Application.Scanning;
using QpnManager.Domain.Matching;

namespace QpnManager.Application.Matching;

/// <summary>One candidate row to persist. <c>Reason</c> is shown in the matching review screen.</summary>
public sealed record MatchLink(long QpnId, long FileIndexId, string Method, double Score, string Reason);

/// <summary>A candidate surfaced by the matcher for human review.</summary>
public sealed record MatchingCandidate(
    long QpnId,
    long FileIndexId,
    string QpnCode,
    string FileName,
    string Method,
    double Score,
    string? Reason,
    DateTimeOffset CreatedAt);

/// <summary>Persistence port for the matching result tables.</summary>
public interface IMatchingIndexStore
{
    /// <summary>
    /// Rebuilds the automatic links of the files that were just evaluated and refreshes candidates.
    /// A confirmed manual link (D-008) and a link of another type are never removed or overwritten.
    /// </summary>
    Task ApplyAsync(
        IReadOnlyList<MatchLink> exactLinks,
        IReadOnlyList<MatchLink> candidates,
        IReadOnlyCollection<long> evaluatedFileIds,
        DateTimeOffset at,
        CancellationToken ct = default);

    /// <summary>Lists candidates awaiting a human decision, optionally filtered.</summary>
    Task<IReadOnlyList<MatchingCandidate>> ListCandidatesAsync(
        long? qpnId = null,
        long? fileIndexId = null,
        CancellationToken ct = default);

    /// <summary>
    /// Confirms a candidate as a real link: the row becomes <c>is_confirmed = 1</c> and the matcher
    /// may never overwrite or delete it (D-008, FR-608). A history entry is written.
    /// </summary>
    Task ConfirmLinkAsync(long qpnId, long fileIndexId, string actor, string? reason, DateTimeOffset at, CancellationToken ct = default);

    /// <summary>
    /// Records a human rejection of a candidate and removes it from the pending list. The matcher may
    /// still re-surface it later; the decision itself is preserved in <c>matching_history</c>.
    /// </summary>
    Task RejectCandidateAsync(long qpnId, long fileIndexId, string actor, string? reason, DateTimeOffset at, CancellationToken ct = default);

    /// <summary>
    /// Removes an existing link (automatic or confirmed) and records the decision in history.
    /// </summary>
    Task UnlinkAsync(long qpnId, long fileIndexId, string actor, string? reason, DateTimeOffset at, CancellationToken ct = default);
}

public sealed record MatchingIndexSummary(int FilesScanned, int ExactLinks, int Candidates, int UnlinkedFiles);

/// <summary>
/// T-205: feeds every indexed file through the level-1 matcher and records the result
/// (FR-601…FR-605, FR-607). Only full identity matches become links; everything else is a candidate.
/// </summary>
public sealed class MatchingIndexService
{
    public const string ExactMethod = "ExactFilename";
    public const string NearMissSuffixMethod = "NearMissSuffix";

    private const int QpnPageSize = 5000;
    private const int FilePageSize = 2000;

    private readonly IQpnRepository _qpnRepository;
    private readonly IFileIndexStore _fileIndex;
    private readonly IMatchingIndexStore _store;
    private readonly ExactFilenameMatcher _matcher;
    private readonly IClock _clock;

    public MatchingIndexService(
        IQpnRepository qpnRepository,
        IFileIndexStore fileIndex,
        IMatchingIndexStore store,
        ExactFilenameMatcher? matcher = null,
        IClock? clock = null)
    {
        _qpnRepository = qpnRepository ?? throw new ArgumentNullException(nameof(qpnRepository));
        _fileIndex = fileIndex ?? throw new ArgumentNullException(nameof(fileIndex));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _matcher = matcher ?? new ExactFilenameMatcher();
        _clock = clock ?? SystemClock.Instance;
    }

    public async Task<MatchingIndexSummary> IndexAllAsync(CancellationToken ct = default)
    {
        var byCode = new Dictionary<string, long>(StringComparer.Ordinal);
        var byNumericPart = new Dictionary<string, List<long>>(StringComparer.Ordinal);

        for (var offset = 0; ; offset += QpnPageSize)
        {
            var page = await _qpnRepository.ListAsync(QpnPageSize, offset, ct);
            foreach (var record in page)
            {
                byCode[record.Identifier.Code] = record.Id;
                if (!byNumericPart.TryGetValue(record.Identifier.NumericPart, out var ids))
                {
                    ids = [];
                    byNumericPart[record.Identifier.NumericPart] = ids;
                }

                ids.Add(record.Id);
            }

            if (page.Count < QpnPageSize)
            {
                break;
            }
        }

        int files = 0, exactLinks = 0, candidates = 0, unlinked = 0;

        for (var offset = 0; ; offset += FilePageSize)
        {
            var page = await _fileIndex.ListAvailableAsync(FilePageSize, offset, ct);
            if (page.Count == 0)
            {
                break;
            }

            var links = new List<MatchLink>();
            var nearMisses = new List<MatchLink>();

            foreach (var file in page)
            {
                ct.ThrowIfCancellationRequested();
                files++;

                var scanned = _matcher.Scan(file.FileName);
                if (scanned.Count == 0)
                {
                    unlinked++;
                    continue;
                }

                var exactForFile = 0;
                foreach (var candidate in scanned)
                {
                    if (!byCode.TryGetValue(candidate.Identifier.Code, out var qpnId))
                    {
                        continue;
                    }

                    links.Add(new MatchLink(
                        qpnId,
                        file.Id,
                        ExactMethod,
                        1.0,
                        "Exact filename identity (numeric part + suffix)."));
                    exactForFile++;
                    exactLinks++;
                }

                if (exactForFile > 0)
                {
                    continue;
                }

                // Same numeric part but a different suffix: a candidate for the review screen only (FR-607).
                var numericPart = scanned
                    .Select(s => s.Identifier.NumericPart)
                    .FirstOrDefault(byNumericPart.ContainsKey);

                if (numericPart is null)
                {
                    unlinked++;
                    continue;
                }

                foreach (var qpnId in byNumericPart[numericPart].Take(3))
                {
                    nearMisses.Add(new MatchLink(
                        qpnId,
                        file.Id,
                        NearMissSuffixMethod,
                        0.6,
                        "Same numeric part, different suffix; suffix is part of identity, so this needs a human decision."));
                    candidates++;
                }
            }

            await _store.ApplyAsync(links, nearMisses, page.Select(f => f.Id).ToList(), _clock.UtcNow, ct);

            if (page.Count < FilePageSize)
            {
                break;
            }
        }

        return new MatchingIndexSummary(files, exactLinks, candidates, unlinked);
    }
}
