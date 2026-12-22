using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using QpnManager.Application.Search;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Infrastructure.Search;

/// <summary>
/// SQLite + FTS5 persistence and search engine for <see cref="IDocumentSearchStore"/>.
/// Searches across QPN records, indexed file names, and FTS5 document contents.
/// </summary>
public sealed class SqliteDocumentSearchStore : IDocumentSearchStore
{
    private readonly SqliteConnectionFactory _factory;

    public SqliteDocumentSearchStore(SqliteConnectionFactory factory)
        => _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    public async Task ReplaceFileContentAsync(
        long fileIndexId,
        IReadOnlyList<ExtractedTextUnit> units,
        DateTimeOffset at,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(units);
        await using var connection = await _factory.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(ct);
        var stamp = at.ToString("O");

        await using (var delContent = connection.CreateCommand())
        {
            delContent.Transaction = tx;
            delContent.CommandText = "DELETE FROM document_content WHERE file_index_id = $fileId;";
            delContent.Parameters.AddWithValue("$fileId", fileIndexId);
            await delContent.ExecuteNonQueryAsync(ct);
        }

        await using (var delFts = connection.CreateCommand())
        {
            delFts.Transaction = tx;
            delFts.CommandText = "DELETE FROM document_fts WHERE file_index_id = $fileId;";
            delFts.Parameters.AddWithValue("$fileId", fileIndexId);
            await delFts.ExecuteNonQueryAsync(ct);
        }

        if (units.Count > 0)
        {
            await using var insContent = connection.CreateCommand();
            insContent.Transaction = tx;
            insContent.CommandText = """
                INSERT INTO document_content(file_index_id, unit_type, unit_ref, body, created_at)
                VALUES ($fileId, $type, $ref, $body, $at);
                """;
            var pFile = insContent.Parameters.Add("$fileId", SqliteType.Integer);
            var pType = insContent.Parameters.Add("$type", SqliteType.Text);
            var pRef = insContent.Parameters.Add("$ref", SqliteType.Text);
            var pBody = insContent.Parameters.Add("$body", SqliteType.Text);
            var pAt = insContent.Parameters.Add("$at", SqliteType.Text);

            await using var insFts = connection.CreateCommand();
            insFts.Transaction = tx;
            insFts.CommandText = """
                INSERT INTO document_fts(body, unit_ref, file_index_id)
                VALUES ($body, $ref, $fileId);
                """;
            var fBody = insFts.Parameters.Add("$body", SqliteType.Text);
            var fRef = insFts.Parameters.Add("$ref", SqliteType.Text);
            var fFile = insFts.Parameters.Add("$fileId", SqliteType.Integer);

            foreach (var unit in units)
            {
                pFile.Value = fileIndexId;
                pType.Value = unit.UnitType;
                pRef.Value = unit.UnitRef;
                pBody.Value = unit.Body;
                pAt.Value = stamp;
                await insContent.ExecuteNonQueryAsync(ct);

                fBody.Value = unit.Body;
                fRef.Value = unit.UnitRef;
                fFile.Value = fileIndexId;
                await insFts.ExecuteNonQueryAsync(ct);
            }
        }

        await tx.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int limit = 100, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var trimmed = query.Trim();
        var likePattern = $"%{EscapeLike(trimmed)}%";
        var maxPerBucket = Math.Clamp(limit, 1, 200);
        var hits = new List<SearchHit>();

        await using var connection = await _factory.OpenAsync(ct);

        // 1. QPN records (code, model, part_number, customer, defect, cause, note)
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                SELECT id, code, status, completeness,
                       COALESCE(model, ''), COALESCE(customer, ''), COALESCE(defect, ''), COALESCE(cause, ''), COALESCE(note, ''), COALESCE(improvement, '')
                  FROM qpn_records
                 WHERE code LIKE $like ESCAPE '\'
                    OR model LIKE $like ESCAPE '\'
                    OR part_number LIKE $like ESCAPE '\'
                    OR customer LIKE $like ESCAPE '\'
                    OR defect LIKE $like ESCAPE '\'
                    OR cause LIKE $like ESCAPE '\'
                    OR improvement LIKE $like ESCAPE '\'
                    OR note LIKE $like ESCAPE '\'
                 ORDER BY is_pinned DESC, updated_at DESC
                 LIMIT $limit;
                """;
            cmd.Parameters.AddWithValue("$like", likePattern);
            cmd.Parameters.AddWithValue("$limit", maxPerBucket);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var summaryParts = new[] { reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7), reader.GetString(8), reader.GetString(9) }
                    .Where(s => !string.IsNullOrWhiteSpace(s));
                var snippet = string.Join(" · ", summaryParts);
                hits.Add(new SearchHit(
                    "QPN",
                    reader.GetString(1),
                    $"{reader.GetString(2)} · {reader.GetString(3)}",
                    string.IsNullOrWhiteSpace(snippet) ? "Hồ sơ QPN khớp mã" : snippet,
                    reader.GetInt64(0),
                    null,
                    null,
                    null));
            }
        }

        // 2. File names
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                SELECT id, file_name, path, extension
                  FROM file_index
                 WHERE file_name LIKE $like ESCAPE '\'
                 ORDER BY is_available DESC, file_name
                 LIMIT $limit;
                """;
            cmd.Parameters.AddWithValue("$like", likePattern);
            cmd.Parameters.AddWithValue("$limit", maxPerBucket);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                hits.Add(new SearchHit(
                    "Tệp",
                    reader.GetString(1),
                    reader.GetString(3),
                    reader.GetString(2),
                    null,
                    reader.GetInt64(0),
                    reader.GetString(2),
                    null));
            }
        }

        // 3. FTS5 full-text content search with snippets
        var ftsQuery = BuildSafeFtsQuery(trimmed);
        if (!string.IsNullOrEmpty(ftsQuery))
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                SELECT f.id, f.file_name, f.path, d.unit_ref,
                       snippet(document_fts, 0, '[', ']', '…', 18) AS snip
                  FROM document_fts d
                  JOIN file_index f ON f.id = d.file_index_id
                 WHERE document_fts MATCH $q
                 ORDER BY bm25(document_fts)
                 LIMIT $limit;
                """;
            cmd.Parameters.AddWithValue("$q", ftsQuery);
            cmd.Parameters.AddWithValue("$limit", maxPerBucket);

            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var unitRef = reader.IsDBNull(3) ? "Nội dung" : reader.GetString(3);
                hits.Add(new SearchHit(
                    "Nội dung (FTS5)",
                    reader.GetString(1),
                    unitRef,
                    reader.IsDBNull(4) ? string.Empty : reader.GetString(4).Replace('\r', ' ').Replace('\n', ' '),
                    null,
                    reader.GetInt64(0),
                    reader.GetString(2),
                    unitRef));
            }
        }

        return hits;
    }

    public async Task<int> CountIndexedFilesAsync(CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(DISTINCT file_index_id) FROM document_content;";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    internal static string BuildSafeFtsQuery(string raw)
    {
        var tokens = raw
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.Replace("\"", string.Empty))
            .Where(t => t.Length > 0)
            .Take(12)
            .ToList();

        if (tokens.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        for (var i = 0; i < tokens.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(" AND ");
            }

            sb.Append('"').Append(tokens[i]).Append('"');
        }

        return sb.ToString();
    }

    private static string EscapeLike(string value)
        => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
