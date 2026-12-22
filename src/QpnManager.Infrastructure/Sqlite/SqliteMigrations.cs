using Microsoft.Data.Sqlite;

namespace QpnManager.Infrastructure.Sqlite;

/// <summary>
/// Versioned schema migrations tracked with <c>PRAGMA user_version</c> plus a <c>schema_migrations</c> audit table.
/// Each migration runs in a single transaction; a failure leaves the database at the previous version.
/// </summary>
public static class SqliteMigrations
{
    public const int LatestVersion = 3;

    public static IReadOnlyList<Migration> All { get; } =
    [
        new Migration(1, "initial_schema", InitialSchema),
        new Migration(2, "qpn_record_details", QpnRecordDetailsSchema),
        new Migration(3, "qpn_improvement", "ALTER TABLE qpn_records ADD COLUMN improvement TEXT NULL;"),
    ];

    public static async Task<int> MigrateAsync(SqliteConnection connection, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA synchronous=NORMAL;";
            await pragma.ExecuteNonQueryAsync(ct);
        }

        int current;
        await using (var read = connection.CreateCommand())
        {
            read.CommandText = "PRAGMA user_version;";
            current = Convert.ToInt32(await read.ExecuteScalarAsync(ct));
        }

        // A migration is the one moment where a bug can destroy data that cannot be recreated.
        // Take a consistent snapshot before touching the schema; never migrate an unknown database
        // without leaving a recoverable copy behind.
        string? backupPath = null;
        var needsMigration = All.Any(m => m.Version > current);
        if (needsMigration && !string.IsNullOrWhiteSpace(connection.DataSource) && File.Exists(connection.DataSource))
        {
            var directory = Path.GetDirectoryName(connection.DataSource);
            if (string.IsNullOrEmpty(directory))
            {
                directory = Directory.GetCurrentDirectory();
            }

            var backupDirectory = Path.Combine(directory, "backups");
            Directory.CreateDirectory(backupDirectory);
            backupPath = Path.Combine(
                backupDirectory,
                $"{Path.GetFileNameWithoutExtension(connection.DataSource)}.v{current}.{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}.bak");

            var backupConnectionString = new SqliteConnectionStringBuilder
            {
                DataSource = backupPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
            }.ToString();

            await using var backupConnection = new SqliteConnection(backupConnectionString);
            await backupConnection.OpenAsync(ct);
            connection.BackupDatabase(backupConnection);
            await backupConnection.CloseAsync();
        }

        foreach (var migration in All.OrderBy(m => m.Version))
        {
            if (migration.Version <= current)
            {
                continue;
            }

            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct);

            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = transaction;
                cmd.CommandText = migration.Sql;
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await using (var stamp = connection.CreateCommand())
            {
                stamp.Transaction = transaction;
                stamp.CommandText =
                    $"PRAGMA user_version={migration.Version};" +
                    "INSERT INTO schema_migrations(version, name, applied_at) VALUES ($v, $n, $t);";
                stamp.Parameters.AddWithValue("$v", migration.Version);
                stamp.Parameters.AddWithValue("$n", migration.Name);
                stamp.Parameters.AddWithValue("$t", DateTimeOffset.UtcNow.ToString("O"));
                await stamp.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);
            current = migration.Version;
        }

        // The audit table only exists after the first migration, so the backup record is written
        // after the schema work, not before it.
        if (backupPath is not null && TableExists(connection, "backup_history"))
        {
            await using var history = connection.CreateCommand();
            history.CommandText =
                "INSERT INTO backup_history(path, size_bytes, status, created_at) VALUES ($path, $size, $status, $created);";
            history.Parameters.AddWithValue("$path", backupPath);
            history.Parameters.AddWithValue("$size", new FileInfo(backupPath).Length);
            history.Parameters.AddWithValue("$status", "Created");
            history.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O"));
            await history.ExecuteNonQueryAsync(ct);
        }

        return current;
    }

    private static bool TableExists(SqliteConnection connection, string tableName)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name;";
        cmd.Parameters.AddWithValue("$name", tableName);
        return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
    }

    private const string InitialSchema = """
        CREATE TABLE IF NOT EXISTS schema_migrations (
            version    INTEGER PRIMARY KEY,
            name       TEXT NOT NULL,
            applied_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS qpn_records (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            code        TEXT NOT NULL UNIQUE,
            numeric_part TEXT NOT NULL,
            suffix      TEXT NULL,
            status      TEXT NOT NULL DEFAULT 'New',
            completeness TEXT NOT NULL DEFAULT 'Unknown',
            note        TEXT NULL,
            is_pinned   INTEGER NOT NULL DEFAULT 0,
            is_archived INTEGER NOT NULL DEFAULT 0,
            created_at  TEXT NOT NULL,
            updated_at  TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_qpn_records_numeric ON qpn_records(numeric_part);
        CREATE INDEX IF NOT EXISTS ix_qpn_records_status ON qpn_records(is_archived, status);

        CREATE TABLE IF NOT EXISTS qpn_metadata (
            id     INTEGER PRIMARY KEY AUTOINCREMENT,
            qpn_id INTEGER NOT NULL REFERENCES qpn_records(id) ON DELETE CASCADE,
            key    TEXT NOT NULL,
            value  TEXT NOT NULL,
            UNIQUE (qpn_id, key)
        );

        CREATE TABLE IF NOT EXISTS file_index (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            path          TEXT NOT NULL UNIQUE,
            file_name     TEXT NOT NULL,
            extension     TEXT NOT NULL,
            size_bytes    INTEGER NOT NULL DEFAULT 0,
            modified_at   TEXT NULL,
            sha256        TEXT NULL,
            is_available  INTEGER NOT NULL DEFAULT 1,
            last_seen_at  TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_file_index_sha ON file_index(sha256);
        CREATE INDEX IF NOT EXISTS ix_file_index_name ON file_index(file_name);

        CREATE TABLE IF NOT EXISTS qpn_file_links (
            id             INTEGER PRIMARY KEY AUTOINCREMENT,
            qpn_id         INTEGER NOT NULL REFERENCES qpn_records(id) ON DELETE CASCADE,
            file_index_id  INTEGER NOT NULL REFERENCES file_index(id) ON DELETE CASCADE,
            link_type      TEXT NOT NULL DEFAULT 'Qpn',
            is_confirmed   INTEGER NOT NULL DEFAULT 0,
            created_at     TEXT NOT NULL,
            confirmed_at   TEXT NULL,
            UNIQUE (qpn_id, file_index_id, link_type)
        );

        CREATE TABLE IF NOT EXISTS document_versions (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            file_index_id INTEGER NOT NULL REFERENCES file_index(id) ON DELETE CASCADE,
            version_label TEXT NULL,
            sha256        TEXT NOT NULL,
            created_at    TEXT NOT NULL,
            UNIQUE (file_index_id, sha256)
        );

        CREATE TABLE IF NOT EXISTS document_content (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            file_index_id INTEGER NOT NULL REFERENCES file_index(id) ON DELETE CASCADE,
            unit_type     TEXT NOT NULL,
            unit_ref      TEXT NULL,
            body          TEXT NOT NULL,
            created_at    TEXT NOT NULL,
            UNIQUE (file_index_id, unit_type, unit_ref)
        );

        CREATE TABLE IF NOT EXISTS document_chunks (
            id                  INTEGER PRIMARY KEY AUTOINCREMENT,
            document_content_id INTEGER NOT NULL REFERENCES document_content(id) ON DELETE CASCADE,
            chunk_index         INTEGER NOT NULL,
            body                TEXT NOT NULL,
            token_count         INTEGER NOT NULL DEFAULT 0,
            UNIQUE (document_content_id, chunk_index)
        );

        CREATE VIRTUAL TABLE IF NOT EXISTS document_fts USING fts5(
            body,
            unit_ref UNINDEXED,
            file_index_id UNINDEXED,
            tokenize='unicode61 remove_diacritics 2'
        );

        CREATE TABLE IF NOT EXISTS document_embeddings (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            chunk_id   INTEGER NOT NULL REFERENCES document_chunks(id) ON DELETE CASCADE,
            model      TEXT NOT NULL,
            dimensions INTEGER NOT NULL,
            vector     BLOB NOT NULL,
            created_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS matching_candidates (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            qpn_id        INTEGER NOT NULL REFERENCES qpn_records(id) ON DELETE CASCADE,
            file_index_id INTEGER NOT NULL REFERENCES file_index(id) ON DELETE CASCADE,
            method        TEXT NOT NULL,
            score         REAL NOT NULL,
            reason        TEXT NULL,
            created_at    TEXT NOT NULL,
            UNIQUE (qpn_id, file_index_id, method)
        );

        CREATE TABLE IF NOT EXISTS matching_history (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            qpn_id        INTEGER NOT NULL REFERENCES qpn_records(id) ON DELETE CASCADE,
            file_index_id INTEGER NOT NULL REFERENCES file_index(id) ON DELETE CASCADE,
            action        TEXT NOT NULL,
            actor         TEXT NOT NULL,
            reason        TEXT NULL,
            created_at    TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS deadlines (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            qpn_id     INTEGER NOT NULL REFERENCES qpn_records(id) ON DELETE CASCADE,
            kind       TEXT NOT NULL DEFAULT 'Countermeasure',
            due_at     TEXT NOT NULL,
            state      TEXT NOT NULL DEFAULT 'OnTrack',
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS workflow_history (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            qpn_id      INTEGER NOT NULL REFERENCES qpn_records(id) ON DELETE CASCADE,
            from_status TEXT NULL,
            to_status   TEXT NOT NULL,
            note        TEXT NULL,
            created_at  TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS watch_folders (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            path       TEXT NOT NULL UNIQUE,
            kind       TEXT NOT NULL,
            recursive  INTEGER NOT NULL DEFAULT 1,
            is_enabled INTEGER NOT NULL DEFAULT 1,
            created_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS import_batches (
            id           INTEGER PRIMARY KEY AUTOINCREMENT,
            source_label TEXT NOT NULL,
            started_at   TEXT NOT NULL,
            completed_at TEXT NULL,
            added        INTEGER NOT NULL DEFAULT 0,
            skipped      INTEGER NOT NULL DEFAULT 0,
            invalid      INTEGER NOT NULL DEFAULT 0,
            status       TEXT NOT NULL DEFAULT 'InProgress'
        );

        CREATE TABLE IF NOT EXISTS import_batch_items (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            batch_id   INTEGER NOT NULL REFERENCES import_batches(id) ON DELETE CASCADE,
            qpn_id     INTEGER NULL REFERENCES qpn_records(id) ON DELETE SET NULL,
            raw_value  TEXT NOT NULL,
            code       TEXT NULL,
            status     TEXT NOT NULL,
            message    TEXT NULL,
            created_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS preview_cache (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            file_index_id INTEGER NOT NULL UNIQUE REFERENCES file_index(id) ON DELETE CASCADE,
            cache_path    TEXT NOT NULL,
            sha256        TEXT NOT NULL,
            created_at    TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS ocr_cache (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            file_index_id INTEGER NOT NULL REFERENCES file_index(id) ON DELETE CASCADE,
            language      TEXT NOT NULL,
            body          TEXT NOT NULL,
            created_at    TEXT NOT NULL,
            UNIQUE (file_index_id, language)
        );

        CREATE TABLE IF NOT EXISTS processing_jobs (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            kind       TEXT NOT NULL,
            target_id  INTEGER NULL,
            status     TEXT NOT NULL DEFAULT 'Queued',
            attempts   INTEGER NOT NULL DEFAULT 0,
            error      TEXT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS activity_logs (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            kind       TEXT NOT NULL,
            message    TEXT NOT NULL,
            payload    TEXT NULL,
            created_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS backup_history (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            path       TEXT NOT NULL,
            size_bytes INTEGER NOT NULL DEFAULT 0,
            status     TEXT NOT NULL,
            created_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS app_settings (
            key        TEXT PRIMARY KEY,
            value      TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );
        """;

    /// <summary>Master Plan M02 requires structured record fields; stored as columns to keep 22 tables.</summary>
    private const string QpnRecordDetailsSchema = """
        ALTER TABLE qpn_records ADD COLUMN model TEXT NULL;
        ALTER TABLE qpn_records ADD COLUMN part_number TEXT NULL;
        ALTER TABLE qpn_records ADD COLUMN customer TEXT NULL;
        ALTER TABLE qpn_records ADD COLUMN process TEXT NULL;
        ALTER TABLE qpn_records ADD COLUMN occurred_on TEXT NULL;
        ALTER TABLE qpn_records ADD COLUMN defect TEXT NULL;
        ALTER TABLE qpn_records ADD COLUMN quantity INTEGER NULL;
        ALTER TABLE qpn_records ADD COLUMN cause TEXT NULL;
        CREATE INDEX IF NOT EXISTS ix_qpn_records_model ON qpn_records(model);
        CREATE INDEX IF NOT EXISTS ix_qpn_records_customer ON qpn_records(customer);
        """;

    public sealed record Migration(int Version, string Name, string Sql);
}
