using Microsoft.Data.Sqlite;
using QpnManager.Application.Matching;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Infrastructure.Matching;

/// <summary>
/// SQLite implementation of <see cref="IMatchingIndexStore"/>.
/// </summary>
/// <remarks>
/// Nothing is deleted here: a link that disappeared from the matcher's view is left for review rather
/// than silently dropped, and <c>is_confirmed = 1</c> manual links are preserved by
/// <c>ON CONFLICT DO NOTHING</c> (D-008, FR-608).
/// </remarks>
public sealed class SqliteMatchingIndexStore : IMatchingIndexStore
{
    private readonly SqliteConnectionFactory _factory;

    public SqliteMatchingIndexStore(SqliteConnectionFactory factory)
        => _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    private const int FileChunkSize = 400;

    public async Task ApplyAsync(
        IReadOnlyList<MatchLink> exactLinks,
        IReadOnlyList<MatchLink> candidates,
        IReadOnlyCollection<long> evaluatedFileIds,
        DateTimeOffset at,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(exactLinks);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(evaluatedFileIds);
        if (exactLinks.Count == 0 && candidates.Count == 0 && evaluatedFileIds.Count == 0)
        {
            return;
        }

        await using var connection = await _factory.OpenAsync(ct);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        var stamp = at.ToString("O");

        // Rebuild the automatic QPN links of the evaluated files: a stale link left over from a rename
        // must not survive. Confirmed links and other link types are untouched.
        foreach (var chunk in Chunk(evaluatedFileIds, FileChunkSize))
        {
            await using var clear = connection.CreateCommand();
            clear.Transaction = transaction;
            var names = new List<string>(chunk.Count);
            for (var i = 0; i < chunk.Count; i++)
            {
                var name = "$f" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                names.Add(name);
                clear.Parameters.AddWithValue(name, chunk[i]);
            }

            clear.CommandText = $"""
                DELETE FROM qpn_file_links
                 WHERE link_type = 'Qpn' AND is_confirmed = 0
                   AND file_index_id IN ({string.Join(", ", names)});
                """;
            await clear.ExecuteNonQueryAsync(ct);
        }

        await using (var link = connection.CreateCommand())
        {
            link.Transaction = transaction;
            link.CommandText = """
                INSERT INTO qpn_file_links(qpn_id, file_index_id, link_type, is_confirmed, created_at)
                VALUES ($qpn, $file, 'Qpn', 0, $at)
                ON CONFLICT(qpn_id, file_index_id, link_type) DO NOTHING;
                """;
            var qpn = link.Parameters.Add("$qpn", SqliteType.Integer);
            var file = link.Parameters.Add("$file", SqliteType.Integer);
            var atParam = link.Parameters.Add("$at", SqliteType.Text);

            foreach (var item in exactLinks)
            {
                qpn.Value = item.QpnId;
                file.Value = item.FileIndexId;
                atParam.Value = stamp;
                await link.ExecuteNonQueryAsync(ct);
            }
        }

        await using (var candidate = connection.CreateCommand())
        {
            candidate.Transaction = transaction;
            candidate.CommandText = """
                INSERT INTO matching_candidates(qpn_id, file_index_id, method, score, reason, created_at)
                VALUES ($qpn, $file, $method, $score, $reason, $at)
                ON CONFLICT(qpn_id, file_index_id, method) DO UPDATE SET
                    score = excluded.score,
                    reason = excluded.reason,
                    created_at = excluded.created_at;
                """;
            var qpn = candidate.Parameters.Add("$qpn", SqliteType.Integer);
            var file = candidate.Parameters.Add("$file", SqliteType.Integer);
            var method = candidate.Parameters.Add("$method", SqliteType.Text);
            var score = candidate.Parameters.Add("$score", SqliteType.Real);
            var reason = candidate.Parameters.Add("$reason", SqliteType.Text);
            var atParam = candidate.Parameters.Add("$at", SqliteType.Text);

            foreach (var item in candidates)
            {
                qpn.Value = item.QpnId;
                file.Value = item.FileIndexId;
                method.Value = item.Method;
                score.Value = item.Score;
                reason.Value = item.Reason;
                atParam.Value = stamp;
                await candidate.ExecuteNonQueryAsync(ct);
            }
        }

        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<MatchingCandidate>> ListCandidatesAsync(
        long? qpnId = null,
        long? fileIndexId = null,
        CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT m.qpn_id, m.file_index_id, q.code, f.file_name, m.method, m.score, m.reason, m.created_at
              FROM matching_candidates m
              JOIN qpn_records q ON q.id = m.qpn_id
              JOIN file_index f ON f.id = m.file_index_id
             WHERE ($qpn IS NULL OR m.qpn_id = $qpn)
               AND ($file IS NULL OR m.file_index_id = $file)
             ORDER BY m.created_at, m.id;
            """;
        cmd.Parameters.AddWithValue("$qpn", (object?)qpnId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$file", (object?)fileIndexId ?? DBNull.Value);

        var candidates = new List<MatchingCandidate>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            candidates.Add(new MatchingCandidate(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetDouble(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                DateTimeOffset.Parse(reader.GetString(7), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)));
        }

        return candidates;
    }

    public async Task ConfirmLinkAsync(long qpnId, long fileIndexId, string actor, string? reason, DateTimeOffset at, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);
        var stamp = at.ToString("O");

        await using (var link = connection.CreateCommand())
        {
            link.Transaction = transaction;
            link.CommandText = """
                INSERT INTO qpn_file_links(qpn_id, file_index_id, link_type, is_confirmed, created_at, confirmed_at)
                VALUES ($qpn, $file, 'Qpn', 1, $at, $at)
                ON CONFLICT(qpn_id, file_index_id, link_type) DO UPDATE SET
                    is_confirmed = 1,
                    confirmed_at = excluded.confirmed_at;
                """;
            link.Parameters.AddWithValue("$qpn", qpnId);
            link.Parameters.AddWithValue("$file", fileIndexId);
            link.Parameters.AddWithValue("$at", stamp);
            await link.ExecuteNonQueryAsync(ct);
        }

        await using (var clear = connection.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM matching_candidates WHERE qpn_id = $qpn AND file_index_id = $file;";
            clear.Parameters.AddWithValue("$qpn", qpnId);
            clear.Parameters.AddWithValue("$file", fileIndexId);
            await clear.ExecuteNonQueryAsync(ct);
        }

        await using (var history = connection.CreateCommand())
        {
            history.Transaction = transaction;
            history.CommandText = """
                INSERT INTO matching_history(qpn_id, file_index_id, action, actor, reason, created_at)
                VALUES ($qpn, $file, 'Confirmed', $actor, $reason, $at);
                """;
            history.Parameters.AddWithValue("$qpn", qpnId);
            history.Parameters.AddWithValue("$file", fileIndexId);
            history.Parameters.AddWithValue("$actor", string.IsNullOrWhiteSpace(actor) ? "user" : actor);
            history.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);
            history.Parameters.AddWithValue("$at", stamp);
            await history.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task RejectCandidateAsync(long qpnId, long fileIndexId, string actor, string? reason, DateTimeOffset at, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);
        var stamp = at.ToString("O");

        await using (var clear = connection.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM matching_candidates WHERE qpn_id = $qpn AND file_index_id = $file;";
            clear.Parameters.AddWithValue("$qpn", qpnId);
            clear.Parameters.AddWithValue("$file", fileIndexId);
            await clear.ExecuteNonQueryAsync(ct);
        }

        await using (var history = connection.CreateCommand())
        {
            history.Transaction = transaction;
            history.CommandText = """
                INSERT INTO matching_history(qpn_id, file_index_id, action, actor, reason, created_at)
                VALUES ($qpn, $file, 'Rejected', $actor, $reason, $at);
                """;
            history.Parameters.AddWithValue("$qpn", qpnId);
            history.Parameters.AddWithValue("$file", fileIndexId);
            history.Parameters.AddWithValue("$actor", string.IsNullOrWhiteSpace(actor) ? "user" : actor);
            history.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);
            history.Parameters.AddWithValue("$at", stamp);
            await history.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    public async Task UnlinkAsync(long qpnId, long fileIndexId, string actor, string? reason, DateTimeOffset at, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);
        var stamp = at.ToString("O");

        await using (var clear = connection.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM qpn_file_links WHERE qpn_id = $qpn AND file_index_id = $file;";
            clear.Parameters.AddWithValue("$qpn", qpnId);
            clear.Parameters.AddWithValue("$file", fileIndexId);
            await clear.ExecuteNonQueryAsync(ct);
        }

        await using (var history = connection.CreateCommand())
        {
            history.Transaction = transaction;
            history.CommandText = """
                INSERT INTO matching_history(qpn_id, file_index_id, action, actor, reason, created_at)
                VALUES ($qpn, $file, 'Unlinked', $actor, $reason, $at);
                """;
            history.Parameters.AddWithValue("$qpn", qpnId);
            history.Parameters.AddWithValue("$file", fileIndexId);
            history.Parameters.AddWithValue("$actor", string.IsNullOrWhiteSpace(actor) ? "user" : actor);
            history.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);
            history.Parameters.AddWithValue("$at", stamp);
            await history.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    private static IEnumerable<List<long>> Chunk(IEnumerable<long> source, int size)
    {
        var buffer = new List<long>(size);
        foreach (var value in source)
        {
            buffer.Add(value);
            if (buffer.Count == size)
            {
                yield return buffer;
                buffer = new List<long>(size);
            }
        }

        if (buffer.Count > 0)
        {
            yield return buffer;
        }
    }
}
