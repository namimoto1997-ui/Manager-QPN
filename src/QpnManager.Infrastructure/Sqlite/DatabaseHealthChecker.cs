using Microsoft.Data.Sqlite;

namespace QpnManager.Infrastructure.Sqlite;

/// <summary>Read-only audit of a local QPN database: schema, integrity, counts and orphan references.</summary>
public sealed record DatabaseHealthReport(
    string DatabasePath,
    int SchemaVersion,
    string IntegrityCheck,
    IReadOnlyList<string> ForeignKeyViolations,
    long QpnCount,
    long FileIndexCount,
    long AvailableFileCount,
    long WatchFolderCount,
    long EnabledWatchFolderCount,
    long OrphanLinkCount,
    long OrphanCandidateCount,
    long MissingWatchFolderCount,
    string? LastBackupPath,
    DateTimeOffset CheckedAt);

public sealed class DatabaseHealthChecker
{
    private readonly SqliteConnectionFactory _factory;

    public DatabaseHealthChecker(SqliteConnectionFactory factory)
        => _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    public async Task<DatabaseHealthReport> CheckAsync(CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);

        var version = 0;
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "PRAGMA user_version;";
            version = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
        }

        var integrity = "unknown";
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "PRAGMA integrity_check;";
            var parts = new List<string>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                parts.Add(reader.GetString(0));
            }

            if (parts.Count > 0)
            {
                integrity = string.Join("; ", parts);
            }
        }

        var foreignKeyViolations = new List<string>();
        await using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "PRAGMA foreign_key_check;";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                // table, rowid, parent, fkid
                foreignKeyViolations.Add(
                    $"{reader.GetString(0)} row {reader.GetInt64(1)} -> {reader.GetString(2)} (fk {reader.GetInt64(3)})");
            }
        }

        long qpnCount = TableExists(connection, "qpn_records")
            ? await ScalarCountAsync(connection, "SELECT COUNT(*) FROM qpn_records;", ct)
            : 0;
        long fileCount = TableExists(connection, "file_index")
            ? await ScalarCountAsync(connection, "SELECT COUNT(*) FROM file_index;", ct)
            : 0;
        long availableCount = TableExists(connection, "file_index")
            ? await ScalarCountAsync(connection, "SELECT COUNT(*) FROM file_index WHERE is_available = 1;", ct)
            : 0;
        long watchCount = TableExists(connection, "watch_folders")
            ? await ScalarCountAsync(connection, "SELECT COUNT(*) FROM watch_folders;", ct)
            : 0;
        long enabledWatchCount = TableExists(connection, "watch_folders")
            ? await ScalarCountAsync(connection, "SELECT COUNT(*) FROM watch_folders WHERE is_enabled = 1;", ct)
            : 0;

        long orphanLinks = 0;
        if (TableExists(connection, "qpn_file_links") && TableExists(connection, "qpn_records") && TableExists(connection, "file_index"))
        {
            orphanLinks = await ScalarCountAsync(connection,
                """
                SELECT COUNT(*) FROM qpn_file_links l
                LEFT JOIN qpn_records q ON q.id = l.qpn_id
                LEFT JOIN file_index f ON f.id = l.file_index_id
                WHERE q.id IS NULL OR f.id IS NULL;
                """, ct);
        }

        long orphanCandidates = 0;
        if (TableExists(connection, "matching_candidates") && TableExists(connection, "qpn_records") && TableExists(connection, "file_index"))
        {
            orphanCandidates = await ScalarCountAsync(connection,
                """
                SELECT COUNT(*) FROM matching_candidates m
                LEFT JOIN qpn_records q ON q.id = m.qpn_id
                LEFT JOIN file_index f ON f.id = m.file_index_id
                WHERE q.id IS NULL OR f.id IS NULL;
                """, ct);
        }

        long missingWatchFolders = 0;
        if (TableExists(connection, "watch_folders"))
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT path FROM watch_folders WHERE is_enabled = 1;";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                if (!Directory.Exists(reader.GetString(0)))
                {
                    missingWatchFolders++;
                }
            }
        }

        string? lastBackup = null;
        if (TableExists(connection, "backup_history"))
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT path FROM backup_history ORDER BY id DESC LIMIT 1;";
            var result = await cmd.ExecuteScalarAsync(ct);
            if (result is not null && result is not DBNull)
            {
                lastBackup = Convert.ToString(result);
            }
        }

        return new DatabaseHealthReport(
            _factory.DatabasePath,
            version,
            integrity,
            foreignKeyViolations,
            qpnCount,
            fileCount,
            availableCount,
            watchCount,
            enabledWatchCount,
            orphanLinks,
            orphanCandidates,
            missingWatchFolders,
            lastBackup,
            DateTimeOffset.UtcNow);
    }

    private static async Task<long> ScalarCountAsync(SqliteConnection connection, string sql, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    private static bool TableExists(SqliteConnection connection, string tableName)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        cmd.Parameters.AddWithValue("$name", tableName);
        return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
    }
}