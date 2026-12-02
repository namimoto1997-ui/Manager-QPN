using QpnManager.Domain.Qpn;

namespace QpnManager.Application.Abstractions;

/// <summary>
/// Persistence port for QPN records and import batches. Implemented by SQLite in Infrastructure.
/// The application layer never sees SQL, which keeps Domain/Application testable without a database.
/// </summary>
public interface IQpnRepository
{
    /// <summary>
    /// Creates or upgrades the local schema and returns the resulting version. Idempotent; await it from
    /// an async entry point (startup/load), never block on it from a UI constructor.
    /// </summary>
    Task<int> EnsureSchemaAsync(CancellationToken ct = default);

    /// <summary>Returns which of the supplied canonical codes already exist (case/suffix exact).</summary>
    Task<IReadOnlySet<string>> GetExistingCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct = default);

    Task<long> StartImportBatchAsync(string sourceLabel, DateTimeOffset startedAt, CancellationToken ct = default);

    Task CompleteImportBatchAsync(long batchId, int added, int skipped, int invalid, DateTimeOffset completedAt, CancellationToken ct = default);

    /// <summary>Inserts a new record. Existing records are never modified; returns the existing or new id.</summary>
    Task<long> AddQpnAsync(QpnIdentifier identifier, long batchId, DateTimeOffset createdAt, CancellationToken ct = default);

    /// <summary>
    /// Inserts a whole batch in one round trip (one connection, one transaction), writing one
    /// <c>import_batch_items</c> row per record actually inserted. Codes that already exist are skipped,
    /// never overwritten, and returned codes are exactly the rows this call added.
    /// <paramref name="batchSize"/> is the number of rows per statement, not the number of rows inserted.
    /// </summary>
    Task<IReadOnlyList<string>> AddQpnBatchAsync(
        IReadOnlyCollection<QpnIdentifier> identifiers,
        long batchId,
        DateTimeOffset createdAt,
        int batchSize = 400,
        CancellationToken ct = default);

    Task<QpnRecord?> FindAsync(string code, CancellationToken ct = default);

    Task<QpnRecordDetails?> GetDetailsAsync(string code, CancellationToken ct = default);

    /// <summary>Updates structured details only; never changes identity, notes or links.</summary>
    Task SaveDetailsAsync(string code, QpnRecordDetails details, DateTimeOffset updatedAt, CancellationToken ct = default);

    Task<IReadOnlyList<QpnRecord>> ListAsync(int limit, int offset, CancellationToken ct = default);

    Task<int> CountAsync(CancellationToken ct = default);

    /// <summary>
    /// Safely undoes an import batch: deletes only the records that batch inserted and that have no
    /// document link and no structured details (or note) yet. Records already in use are preserved,
    /// and the batch is marked as undone. Returns the number of records deleted.
    /// </summary>
    Task<int> UndoImportBatchAsync(long batchId, DateTimeOffset undoneAt, CancellationToken ct = default);
}
