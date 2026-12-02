# Contract — IQpnRepository

```csharp
Task<IReadOnlySet<string>> GetExistingCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct);
Task<long> StartImportBatchAsync(string sourceLabel, DateTimeOffset startedAt, CancellationToken ct);
Task CompleteImportBatchAsync(long batchId, int added, int skipped, int invalid, DateTimeOffset completedAt, CancellationToken ct);
Task<long> AddQpnAsync(QpnIdentifier identifier, long batchId, DateTimeOffset createdAt, CancellationToken ct);
Task<QpnRecord?> FindAsync(string code, CancellationToken ct);
Task<IReadOnlyList<QpnRecord>> ListAsync(int limit, int offset, CancellationToken ct);
Task<int> CountAsync(CancellationToken ct);
```

## Guarantees

1. `GetExistingCodesAsync` compares canonical codes exactly (suffix-aware, case canonicalized by the identifier).
2. `AddQpnAsync` never updates an existing row; returns the existing id when the code exists.
3. `CompleteImportBatchAsync` records counts for import history.
4. Batch operations accept up to thousands of codes; implementations chunk parameters.
5. No method writes to, renames or deletes a source document.

## Implementation

`src/QpnManager.Infrastructure/Sqlite/SqliteQpnRepository.cs`. Tests: `SqliteRepositoryTests`.
