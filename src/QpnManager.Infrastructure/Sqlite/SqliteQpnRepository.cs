using System.Globalization;
using Microsoft.Data.Sqlite;
using QpnManager.Application.Abstractions;
using QpnManager.Application.Import;
using QpnManager.Domain.Qpn;

namespace QpnManager.Infrastructure.Sqlite;

/// <summary>SQLite implementation of <see cref="IQpnRepository"/>. All SQL is parameterized.</summary>
public sealed class SqliteQpnRepository : IQpnRepository
{
    private const int ParameterChunkSize = 400;
    private const int MaxInsertBatchSize = 300;

    private readonly SqliteConnectionFactory _factory;

    public SqliteQpnRepository(SqliteConnectionFactory factory)
        => _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    public async Task<int> EnsureSchemaAsync(CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        return await SqliteMigrations.MigrateAsync(connection, ct);
    }

    public async Task<IReadOnlySet<string>> GetExistingCodesAsync(IReadOnlyCollection<string> codes, CancellationToken ct = default)
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        if (codes.Count == 0)
        {
            return existing;
        }

        await using var connection = await _factory.OpenAsync(ct);
        foreach (var chunk in Chunk(codes, ParameterChunkSize))
        {
            await using var cmd = connection.CreateCommand();
            var names = new List<string>(chunk.Count);
            for (var i = 0; i < chunk.Count; i++)
            {
                var name = "$p" + i.ToString(CultureInfo.InvariantCulture);
                names.Add(name);
                cmd.Parameters.AddWithValue(name, chunk[i]);
            }

            cmd.CommandText = $"SELECT code FROM qpn_records WHERE code IN ({string.Join(", ", names)});";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                existing.Add(reader.GetString(0));
            }
        }

        return existing;
    }

    public async Task<long> StartImportBatchAsync(string sourceLabel, DateTimeOffset startedAt, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText =
            "INSERT INTO import_batches(source_label, started_at) VALUES ($label, $started);" +
            "SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$label", sourceLabel ?? string.Empty);
        cmd.Parameters.AddWithValue("$started", startedAt.ToString("O"));
        var result = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt64(result, CultureInfo.InvariantCulture);
    }

    public async Task CompleteImportBatchAsync(long batchId, int added, int skipped, int invalid, DateTimeOffset completedAt, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE import_batches
               SET added = $added, skipped = $skipped, invalid = $invalid, completed_at = $completed, status = 'Completed'
             WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", batchId);
        cmd.Parameters.AddWithValue("$added", added);
        cmd.Parameters.AddWithValue("$skipped", skipped);
        cmd.Parameters.AddWithValue("$invalid", invalid);
        cmd.Parameters.AddWithValue("$completed", completedAt.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<long> AddQpnAsync(QpnIdentifier identifier, long batchId, DateTimeOffset createdAt, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(identifier);

        await using var connection = await _factory.OpenAsync(ct);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO qpn_records(code, numeric_part, suffix, status, completeness, created_at, updated_at)
                VALUES ($code, $numeric, $suffix, 'New', 'Unknown', $created, $created)
                ON CONFLICT(code) DO NOTHING;
                """;
            insert.Parameters.AddWithValue("$code", identifier.Code);
            insert.Parameters.AddWithValue("$numeric", identifier.NumericPart);
            insert.Parameters.AddWithValue("$suffix", (object?)identifier.Suffix ?? DBNull.Value);
            insert.Parameters.AddWithValue("$created", createdAt.ToString("O"));
            await insert.ExecuteNonQueryAsync(ct);
        }

        long id;
        await using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = "SELECT id FROM qpn_records WHERE code = $code;";
            select.Parameters.AddWithValue("$code", identifier.Code);
            id = Convert.ToInt64(await select.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        }

        await using (var item = connection.CreateCommand())
        {
            item.Transaction = transaction;
            item.CommandText = """
                INSERT INTO import_batch_items(batch_id, qpn_id, raw_value, code, status, message, created_at)
                VALUES ($batch, $qpn, $raw, $code, 'Inserted', NULL, $created);
                """;
            item.Parameters.AddWithValue("$batch", batchId);
            item.Parameters.AddWithValue("$qpn", id);
            item.Parameters.AddWithValue("$raw", identifier.Code);
            item.Parameters.AddWithValue("$code", identifier.Code);
            item.Parameters.AddWithValue("$created", createdAt.ToString("O"));
            await item.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return id;
    }

    public async Task<IReadOnlyList<string>> AddQpnBatchAsync(
        IReadOnlyCollection<QpnIdentifier> identifiers,
        long batchId,
        DateTimeOffset createdAt,
        int batchSize = 400,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(identifiers);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        if (identifiers.Count == 0)
        {
            return [];
        }

        var effectiveBatchSize = Math.Min(batchSize, MaxInsertBatchSize);
        var created = createdAt.ToString("O");
        var inserted = new List<(long Id, string Code)>(identifiers.Count);

        await using var connection = await _factory.OpenAsync(ct);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        foreach (var chunk in BatchChunker.Split(identifiers, effectiveBatchSize))
        {
            await using var insert = connection.CreateCommand();
            insert.Transaction = transaction;

            var values = new List<string>(chunk.Count);
            for (var i = 0; i < chunk.Count; i++)
            {
                values.Add($"($code{i}, $numeric{i}, $suffix{i}, 'New', 'Unknown', $created, $created)");
                insert.Parameters.AddWithValue($"$code{i}", chunk[i].Code);
                insert.Parameters.AddWithValue($"$numeric{i}", chunk[i].NumericPart);
                insert.Parameters.AddWithValue($"$suffix{i}", (object?)chunk[i].Suffix ?? DBNull.Value);
            }

            insert.Parameters.AddWithValue("$created", created);
            insert.CommandText = $"""
                INSERT INTO qpn_records(code, numeric_part, suffix, status, completeness, created_at, updated_at)
                VALUES {string.Join(", ", values)}
                ON CONFLICT(code) DO NOTHING
                RETURNING id, code;
                """;

            await using var reader = await insert.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                inserted.Add((reader.GetInt64(0), reader.GetString(1)));
            }
        }

        // Append-only audit trail: exactly one item per record this call inserted.
        foreach (var chunk in BatchChunker.Split(inserted, effectiveBatchSize))
        {
            await using var item = connection.CreateCommand();
            item.Transaction = transaction;

            var values = new List<string>(chunk.Count);
            for (var i = 0; i < chunk.Count; i++)
            {
                values.Add($"($batch, $id{i}, $code{i}, $code{i}, 'Inserted', NULL, $created)");
                item.Parameters.AddWithValue($"$id{i}", chunk[i].Id);
                item.Parameters.AddWithValue($"$code{i}", chunk[i].Code);
            }

            item.Parameters.AddWithValue("$batch", batchId);
            item.Parameters.AddWithValue("$created", created);
            item.CommandText = $"""
                INSERT INTO import_batch_items(batch_id, qpn_id, raw_value, code, status, message, created_at)
                VALUES {string.Join(", ", values)};
                """;
            await item.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return inserted.Select(x => x.Code).ToList();
    }

    public async Task<QpnRecord?> FindAsync(string code, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SelectColumns + " FROM qpn_records WHERE code = $code;";
        cmd.Parameters.AddWithValue("$code", code ?? string.Empty);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Map(reader) : null;
    }

    public async Task<QpnRecordDetails?> GetDetailsAsync(string code, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT model, part_number, customer, process, occurred_on, defect, quantity, cause, improvement
              FROM qpn_records WHERE code = $code;
            """;
        cmd.Parameters.AddWithValue("$code", code ?? string.Empty);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        DateOnly? occurredOn = null;
        if (!reader.IsDBNull(4) && DateOnly.TryParse(reader.GetString(4), CultureInfo.InvariantCulture, out var parsedDate))
        {
            occurredOn = parsedDate;
        }

        return new QpnRecordDetails(
            reader.IsDBNull(0) ? null : reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            occurredOn,
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.IsDBNull(6) ? null : reader.GetInt32(6),
            reader.IsDBNull(7) ? null : reader.GetString(7),
            reader.IsDBNull(8) ? null : reader.GetString(8));
    }

    public async Task SaveDetailsAsync(string code, QpnRecordDetails details, DateTimeOffset updatedAt, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(details);

        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE qpn_records
               SET model = $model, part_number = $part, customer = $customer, process = $process,
                   occurred_on = $occurred, defect = $defect, quantity = $quantity, cause = $cause, improvement = $improvement,
                   updated_at = $updated
             WHERE code = $code;
            """;
        cmd.Parameters.AddWithValue("$code", code ?? string.Empty);
        cmd.Parameters.AddWithValue("$model", (object?)details.Model ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$part", (object?)details.PartNumber ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$customer", (object?)details.Customer ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$process", (object?)details.Process ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$occurred", details.OccurredOn is null ? DBNull.Value : details.OccurredOn.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$defect", (object?)details.Defect ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$quantity", details.Quantity is null ? DBNull.Value : details.Quantity.Value);
        cmd.Parameters.AddWithValue("$cause", (object?)details.Cause ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$improvement", (object?)details.Improvement ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$updated", updatedAt.ToString("O"));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<IReadOnlyList<QpnRecord>> ListAsync(int limit, int offset, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SelectColumns + """
             FROM qpn_records
             WHERE is_archived = 0
             ORDER BY is_pinned DESC, created_at DESC, id DESC
             LIMIT $limit OFFSET $offset;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 5000));
        cmd.Parameters.AddWithValue("$offset", Math.Max(0, offset));

        var records = new List<QpnRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            records.Add(Map(reader));
        }

        return records;
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM qpn_records WHERE is_archived = 0;";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    public async Task<int> UndoImportBatchAsync(long batchId, DateTimeOffset undoneAt, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        int deleted;
        await using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = """
                DELETE FROM qpn_records
                 WHERE id IN (
                     SELECT qpn_id FROM import_batch_items
                      WHERE batch_id = $batch AND qpn_id IS NOT NULL
                 )
                   AND NOT EXISTS (
                       SELECT 1 FROM qpn_file_links l WHERE l.qpn_id = qpn_records.id
                   )
                   AND NOT EXISTS (
                       SELECT 1 FROM deadlines d WHERE d.qpn_id = qpn_records.id
                   )
                   AND NOT EXISTS (
                       SELECT 1 FROM workflow_history w WHERE w.qpn_id = qpn_records.id
                   )
                   AND NOT EXISTS (
                       SELECT 1 FROM qpn_metadata m WHERE m.qpn_id = qpn_records.id
                   )
                   AND NOT EXISTS (
                       SELECT 1 FROM matching_candidates c WHERE c.qpn_id = qpn_records.id
                   )
                   AND note IS NULL
                   AND model IS NULL
                   AND part_number IS NULL
                   AND customer IS NULL
                   AND process IS NULL
                   AND occurred_on IS NULL
                   AND defect IS NULL
                   AND quantity IS NULL
                   AND cause IS NULL AND improvement IS NULL;
                """;
            delete.Parameters.AddWithValue("$batch", batchId);
            deleted = await delete.ExecuteNonQueryAsync(ct);
        }

        await using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE import_batches
                   SET status = 'Undone', completed_at = $completed
                 WHERE id = $id;
                """;
            update.Parameters.AddWithValue("$id", batchId);
            update.Parameters.AddWithValue("$completed", undoneAt.ToString("O"));
            await update.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return deleted;
    }

    private const string SelectColumns =
        "SELECT id, code, numeric_part, suffix, status, completeness, note, is_pinned, is_archived, created_at, updated_at";

    private static QpnRecord Map(SqliteDataReader reader)
    {
        var suffix = reader.IsDBNull(3) ? null : reader.GetString(3);
        var identifier = QpnIdentifier.Create(reader.GetString(2), suffix);
        var status = Enum.TryParse<QpnWorkflowStatus>(reader.GetString(4), ignoreCase: true, out var parsedStatus)
            ? parsedStatus
            : QpnWorkflowStatus.New;
        var completeness = Enum.TryParse<DocumentCompleteness>(reader.GetString(5), ignoreCase: true, out var parsedCompleteness)
            ? parsedCompleteness
            : DocumentCompleteness.Unknown;

        return new QpnRecord(
            reader.GetInt64(0),
            identifier,
            status,
            completeness,
            reader.IsDBNull(6) ? null : reader.GetString(6),
            reader.GetInt64(7) != 0,
            reader.GetInt64(8) != 0,
            DateTimeOffset.Parse(reader.GetString(9), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            DateTimeOffset.Parse(reader.GetString(10), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    private static IEnumerable<List<string>> Chunk(IEnumerable<string> source, int size)
    {
        var buffer = new List<string>(size);
        foreach (var value in source)
        {
            buffer.Add(value);
            if (buffer.Count == size)
            {
                yield return buffer;
                buffer = new List<string>(size);
            }
        }

        if (buffer.Count > 0)
        {
            yield return buffer;
        }
    }
}
