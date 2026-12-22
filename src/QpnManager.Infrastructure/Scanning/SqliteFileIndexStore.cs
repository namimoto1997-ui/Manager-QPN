using System.Globalization;
using Microsoft.Data.Sqlite;
using QpnManager.Application.Scanning;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Infrastructure.Scanning;

/// <summary>
/// SQLite implementation of <see cref="IFileIndexStore"/>. A scan's whole change list is applied in
/// one transaction with reused, parameterized commands so a 100k-file pass stays fast.
/// </summary>
public sealed class SqliteFileIndexStore : IFileIndexStore
{
    private const int ParameterChunkSize = 400;

    private const string SelectColumns =
        "SELECT id, path, file_name, extension, size_bytes, modified_at, sha256, is_available";

    private readonly SqliteConnectionFactory _factory;

    public SqliteFileIndexStore(SqliteConnectionFactory factory)
        => _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    public async Task<IReadOnlyList<IndexedFile>> ListUnderRootAsync(string rootPath, bool recursive, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);

        var root = PathSemantics.Normalize(rootPath);
        var separator = Path.DirectorySeparatorChar;
        var prefix = root.EndsWith(separator) ? root : root + separator;

        var prefixMatch = OperatingSystem.IsWindows()
            ? "substr(path, 1, length($prefix)) = $prefix COLLATE NOCASE"
            : "substr(path, 1, length($prefix)) = $prefix";

        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SelectColumns + $"""
             FROM file_index
             WHERE {prefixMatch}
               AND ($recursive = 1 OR instr(substr(path, length($prefix) + 1), $sep) = 0)
             ORDER BY path;
            """;
        cmd.Parameters.AddWithValue("$prefix", prefix);
        cmd.Parameters.AddWithValue("$recursive", recursive ? 1 : 0);
        cmd.Parameters.AddWithValue("$sep", separator.ToString());

        var files = new List<IndexedFile>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            files.Add(Map(reader));
        }

        return files;
    }

    public async Task<IReadOnlyList<IndexedFile>> ListAvailableAsync(int limit, int offset, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = SelectColumns + """
             FROM file_index
             WHERE is_available = 1
             ORDER BY id
             LIMIT $limit OFFSET $offset;
            """;
        cmd.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 100_000));
        cmd.Parameters.AddWithValue("$offset", Math.Max(0, offset));

        var files = new List<IndexedFile>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            files.Add(Map(reader));
        }

        return files;
    }

    public async Task ApplyAsync(IReadOnlyList<FileIndexChange> changes, DateTimeOffset seenAt, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count == 0)
        {
            return;
        }

        await using var connection = await _factory.OpenAsync(ct);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

        var seen = seenAt.ToString("O");
        await using var insert = BuildInsert(connection, transaction);
        await using var update = BuildUpdate(connection, transaction);

        // Unchanged rows only need last_seen_at, so they are collected and written in chunked
        // UPDATEs: a warm pass over 100k files must not issue 100k statements.
        var touchIds = new List<long>();
        var unavailableIds = new List<long>();

        foreach (var change in changes)
        {
            var entry = change.Entry;
            switch (change.Kind)
            {
                case FileIndexChangeKind.Add:
                    insert.Parameters["$path"].Value = entry.Path;
                    insert.Parameters["$name"].Value = entry.FileName;
                    insert.Parameters["$ext"].Value = entry.Extension;
                    insert.Parameters["$size"].Value = entry.SizeBytes;
                    insert.Parameters["$modified"].Value = Format(entry.ModifiedAt);
                    insert.Parameters["$sha"].Value = (object?)entry.Sha256 ?? DBNull.Value;
                    insert.Parameters["$available"].Value = entry.IsAvailable ? 1 : 0;
                    insert.Parameters["$seen"].Value = seen;
                    await insert.ExecuteNonQueryAsync(ct);
                    break;

                case FileIndexChangeKind.Update:
                    update.Parameters["$id"].Value = change.Id;
                    update.Parameters["$path"].Value = entry.Path;
                    update.Parameters["$name"].Value = entry.FileName;
                    update.Parameters["$ext"].Value = entry.Extension;
                    update.Parameters["$size"].Value = entry.SizeBytes;
                    update.Parameters["$modified"].Value = Format(entry.ModifiedAt);
                    update.Parameters["$sha"].Value = (object?)entry.Sha256 ?? DBNull.Value;
                    update.Parameters["$available"].Value = entry.IsAvailable ? 1 : 0;
                    update.Parameters["$seen"].Value = seen;
                    await update.ExecuteNonQueryAsync(ct);
                    break;

                case FileIndexChangeKind.Touch:
                    touchIds.Add(change.Id);
                    break;

                case FileIndexChangeKind.MarkUnavailable:
                    unavailableIds.Add(change.Id);
                    break;
            }
        }

        foreach (var chunk in Chunk(touchIds, ParameterChunkSize))
        {
            await SetAvailabilityAsync(connection, transaction, chunk, seen, isAvailable: true, ct);
        }

        foreach (var chunk in Chunk(unavailableIds, ParameterChunkSize))
        {
            await SetAvailabilityAsync(connection, transaction, chunk, seen, isAvailable: false, ct);
        }

        await transaction.CommitAsync(ct);
    }

    private static SqliteCommand BuildInsert(SqliteConnection connection, SqliteTransaction transaction)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            INSERT INTO file_index(path, file_name, extension, size_bytes, modified_at, sha256, is_available, last_seen_at)
            VALUES ($path, $name, $ext, $size, $modified, $sha, $available, $seen)
            ON CONFLICT(path) DO UPDATE SET
                file_name = excluded.file_name,
                extension = excluded.extension,
                size_bytes = excluded.size_bytes,
                modified_at = excluded.modified_at,
                sha256 = excluded.sha256,
                is_available = excluded.is_available,
                last_seen_at = excluded.last_seen_at;
            """;
        AddParameters(cmd, "$path", "$name", "$ext", "$size", "$modified", "$sha", "$available", "$seen");
        return cmd;
    }

    private static SqliteCommand BuildUpdate(SqliteConnection connection, SqliteTransaction transaction)
    {
        var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            UPDATE file_index
               SET path = $path, file_name = $name, extension = $ext, size_bytes = $size,
                   modified_at = $modified, sha256 = $sha, is_available = $available, last_seen_at = $seen
             WHERE id = $id;
            """;
        AddParameters(cmd, "$id", "$path", "$name", "$ext", "$size", "$modified", "$sha", "$available", "$seen");
        return cmd;
    }

    private static async Task SetAvailabilityAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        IReadOnlyList<long> ids,
        string seen,
        bool isAvailable,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;

        var names = new List<string>(ids.Count);
        for (var i = 0; i < ids.Count; i++)
        {
            var name = "$id" + i.ToString(CultureInfo.InvariantCulture);
            names.Add(name);
            cmd.Parameters.AddWithValue(name, ids[i]);
        }

        cmd.Parameters.AddWithValue("$seen", seen);
        cmd.CommandText = $"UPDATE file_index SET is_available = {(isAvailable ? 1 : 0)}, last_seen_at = $seen WHERE id IN ({string.Join(", ", names)});";
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static IEnumerable<List<long>> Chunk(IReadOnlyList<long> source, int size)
    {
        for (var start = 0; start < source.Count; start += size)
        {
            var count = Math.Min(size, source.Count - start);
            var buffer = new List<long>(count);
            for (var i = 0; i < count; i++)
            {
                buffer.Add(source[start + i]);
            }

            yield return buffer;
        }
    }

    private static void AddParameters(SqliteCommand cmd, params string[] names)
    {
        foreach (var name in names)
        {
            cmd.Parameters.Add(new SqliteParameter(name, DBNull.Value));
        }
    }

    private static object Format(DateTimeOffset? value)
        => value is null ? DBNull.Value : value.Value.ToString("O");

    private static IndexedFile Map(SqliteDataReader reader) => new(
        reader.GetInt64(0),
        reader.GetString(1),
        reader.GetString(2),
        reader.GetString(3),
        reader.GetInt64(4),
        reader.IsDBNull(5)
            ? null
            : DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        reader.IsDBNull(6) ? null : reader.GetString(6),
        reader.GetInt64(7) != 0);
}
