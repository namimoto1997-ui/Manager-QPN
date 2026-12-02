using QpnManager.Application.Abstractions;

namespace QpnManager.Application.Matching;

/// <summary>
/// Human-in-the-loop use case for document links (FR-204, FR-606): a person reviews the candidates
/// produced by the matcher, confirms or rejects them, and can unlink a document again. Every decision
/// is appended to <c>matching_history</c>; confirmed links are marked <c>is_confirmed = 1</c> so the
/// automatic matcher can never overwrite or remove them (D-008).
/// </summary>
public sealed class ManualLinkService
{
    private readonly IMatchingIndexStore _store;
    private readonly IClock _clock;

    public ManualLinkService(IMatchingIndexStore store, IClock? clock = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _clock = clock ?? SystemClock.Instance;
    }

    public Task<IReadOnlyList<MatchingCandidate>> ListCandidatesAsync(
        long? qpnId = null,
        long? fileIndexId = null,
        CancellationToken ct = default)
        => _store.ListCandidatesAsync(qpnId, fileIndexId, ct);

    public Task ConfirmAsync(long qpnId, long fileIndexId, string actor, string? reason = null, CancellationToken ct = default)
        => _store.ConfirmLinkAsync(qpnId, fileIndexId, actor, reason, _clock.UtcNow, ct);

    public Task RejectAsync(long qpnId, long fileIndexId, string actor, string? reason = null, CancellationToken ct = default)
        => _store.RejectCandidateAsync(qpnId, fileIndexId, actor, reason, _clock.UtcNow, ct);

    public Task UnlinkAsync(long qpnId, long fileIndexId, string actor, string? reason = null, CancellationToken ct = default)
        => _store.UnlinkAsync(qpnId, fileIndexId, actor, reason, _clock.UtcNow, ct);
}