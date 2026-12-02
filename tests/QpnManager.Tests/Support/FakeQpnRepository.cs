using QpnManager.Application.Abstractions;
using QpnManager.Domain.Qpn;

namespace QpnManager.Tests.Support;

internal sealed class FakeQpnRepository : IQpnRepository
{
    private readonly Dictionary<string, QpnRecord> _records = new(StringComparer.Ordinal);
    private readonly Dictionary<string, QpnRecordDetails> _details = new(StringComparer.Ordinal);
    private long _nextId = 1;

    public List<(long BatchId, string SourceLabel, int Added, int Skipped, int Invalid)> Batches { get; } = [];

    public Task<int> EnsureSchemaAsync(CancellationToken ct = default) => Task.FromResult(0);

    public Dictionary<string, string?> Notes { get; } = new(StringComparer.Ordinal);

    public Task<IReadOnlySet<string>> GetExistingCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct = default)
        => Task.FromResult<IReadOnlySet<string>>(codes.Where(_records.ContainsKey).ToHashSet(StringComparer.Ordinal));

    public Task<long> StartImportBatchAsync(string sourceLabel, DateTimeOffset startedAt, CancellationToken ct = default)
        => Task.FromResult<long>(_nextId++);

    public Task CompleteImportBatchAsync(long batchId, int added, int skipped, int invalid, DateTimeOffset completedAt, CancellationToken ct = default)
    {
        Batches.Add((batchId, "completed", added, skipped, invalid));
        return Task.CompletedTask;
    }

    public Task<long> AddQpnAsync(QpnIdentifier identifier, long batchId, DateTimeOffset createdAt, CancellationToken ct = default)
    {
        if (_records.TryGetValue(identifier.Code, out var existing))
        {
            return Task.FromResult(existing.Id);
        }

        var id = _nextId++;
        _records[identifier.Code] = new QpnRecord(
            id,
            identifier,
            QpnWorkflowStatus.New,
            DocumentCompleteness.Unknown,
            Notes.GetValueOrDefault(identifier.Code),
            IsPinned: false,
            IsArchived: false,
            createdAt,
            createdAt);
        return Task.FromResult(id);
    }

    public async Task<IReadOnlyList<string>> AddQpnBatchAsync(
        IReadOnlyCollection<QpnIdentifier> identifiers,
        long batchId,
        DateTimeOffset createdAt,
        int batchSize = 400,
        CancellationToken ct = default)
    {
        var inserted = new List<string>(identifiers.Count);
        foreach (var identifier in identifiers)
        {
            if (_records.ContainsKey(identifier.Code))
            {
                continue;
            }

            await AddQpnAsync(identifier, batchId, createdAt, ct);
            inserted.Add(identifier.Code);
        }

        return inserted;
    }

    public Task<QpnRecord?> FindAsync(string code, CancellationToken ct = default)
        => Task.FromResult(_records.GetValueOrDefault(code));

    public Task<QpnRecordDetails?> GetDetailsAsync(string code, CancellationToken ct = default)
        => Task.FromResult(_details.GetValueOrDefault(code));

    public Task SaveDetailsAsync(string code, QpnRecordDetails details, DateTimeOffset updatedAt, CancellationToken ct = default)
    {
        if (!_records.ContainsKey(code))
        {
            throw new InvalidOperationException($"Unknown QPN '{code}'.");
        }

        _details[code] = details;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<QpnRecord>> ListAsync(int limit, int offset, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<QpnRecord>>(_records.Values.Skip(offset).Take(limit).ToList());

    public Task<int> CountAsync(CancellationToken ct = default) => Task.FromResult(_records.Count);

    public Task<int> UndoImportBatchAsync(long batchId, DateTimeOffset undoneAt, CancellationToken ct = default) => Task.FromResult(0);

    public void Seed(QpnIdentifier identifier, string? note = null, DocumentCompleteness completeness = DocumentCompleteness.MissingCountermeasure)
    {
        Notes[identifier.Code] = note;
        var id = _nextId++;
        _records[identifier.Code] = new QpnRecord(
            id,
            identifier,
            QpnWorkflowStatus.InProgress,
            completeness,
            note,
            IsPinned: true,
            IsArchived: false,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch);
    }
}
