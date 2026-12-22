using Microsoft.Data.Sqlite;
using QpnManager.Infrastructure.Sqlite;
using Xunit;

namespace QpnManager.Tests.Infrastructure;

public sealed class DatabaseSafetyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qpn-desk-safety", Guid.NewGuid().ToString("N"));

    public DatabaseSafetyTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Open_connection_sets_busy_timeout()
    {
        var factory = new SqliteConnectionFactory(Path.Combine(_root, "data", "busy.db"), busyTimeoutMs: 1234);
        await using var connection = await factory.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA busy_timeout;";
        Assert.Equal(1234, Convert.ToInt32(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migration_creates_a_backup_before_changing_schema()
    {
        var dbPath = Path.Combine(_root, "data", "migrate.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

        // Bring the database to schema version 1 manually so the next MigrateAsync has work to do.
        await using (var connection = new SqliteConnection($"Data Source={dbPath}"))
        {
            await connection.OpenAsync();
            await using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON;";
                await pragma.ExecuteNonQueryAsync();
            }

            var migration = SqliteMigrations.All.Single(m => m.Version == 1);
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync();
            await using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = transaction;
                cmd.CommandText = migration.Sql;
                await cmd.ExecuteNonQueryAsync();
            }

            await using (var stamp = connection.CreateCommand())
            {
                stamp.Transaction = transaction;
                stamp.CommandText = "PRAGMA user_version=1; INSERT INTO schema_migrations(version, name, applied_at) VALUES (1, 'initial_schema', '2026-01-01T00:00:00Z');";
                await stamp.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
        }

        SqliteConnection.ClearAllPools();

        var factory = new SqliteConnectionFactory(dbPath);
        await using var migrated = await factory.OpenAsync();
        var versionBefore = 0;
        await using (var read = migrated.CreateCommand())
        {
            read.CommandText = "PRAGMA user_version;";
            versionBefore = Convert.ToInt32(await read.ExecuteScalarAsync());
        }
        Assert.Equal(1, versionBefore);

        var newVersion = await SqliteMigrations.MigrateAsync(migrated);
        Assert.Equal(SqliteMigrations.LatestVersion, newVersion);

        var backupDirectory = Path.Combine(Path.GetDirectoryName(dbPath)!, "backups");
        Assert.True(Directory.Exists(backupDirectory));
        Assert.NotEmpty(Directory.GetFiles(backupDirectory, "*.bak"));

        // The backup is recorded in history once the schema (and its audit table) exist.
        await using var history = migrated.CreateCommand();
        history.CommandText = "SELECT COUNT(*) FROM backup_history;";
        Assert.True(Convert.ToInt32(await history.ExecuteScalarAsync()) >= 1);
    }

    [Fact]
    public async Task Integrity_check_reports_ok_for_a_fresh_database()
    {
        var factory = new SqliteConnectionFactory(Path.Combine(_root, "data", "health.db"));
        var repository = new SqliteQpnRepository(factory);
        await repository.EnsureSchemaAsync();

        var checker = new DatabaseHealthChecker(factory);
        var report = await checker.CheckAsync();

        Assert.Equal("ok", report.IntegrityCheck);
        Assert.Empty(report.ForeignKeyViolations);
        Assert.Equal(0, report.OrphanLinkCount);
        Assert.Equal(0, report.OrphanCandidateCount);
    }

    [Fact]
    public async Task Health_check_reports_real_counts_and_detects_orphan_links()
    {
        var factory = new SqliteConnectionFactory(Path.Combine(_root, "data", "counts.db"));
        var repository = new SqliteQpnRepository(factory);
        await repository.EnsureSchemaAsync();

        var batchId = await repository.StartImportBatchAsync("test", DateTimeOffset.UtcNow);
        await repository.AddQpnAsync(QpnManager.Domain.Qpn.QpnIdentifier.Parse("261130004"), batchId, DateTimeOffset.UtcNow);

        // Simulate an orphan link created with foreign keys disabled.
        await using (var connection = await factory.OpenAsync())
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                PRAGMA foreign_keys = OFF;
                INSERT INTO qpn_file_links(qpn_id, file_index_id, link_type, is_confirmed, created_at)
                VALUES (999999, 888888, 'Qpn', 0, '2026-01-01T00:00:00Z');
                PRAGMA foreign_keys = ON;
                """;
            await cmd.ExecuteNonQueryAsync();
        }

        var checker = new DatabaseHealthChecker(factory);
        var report = await checker.CheckAsync();

        Assert.Equal(1, report.QpnCount);
        Assert.Equal(1, report.OrphanLinkCount);
    }

    [Fact]
    public async Task Backup_succeeds_when_database_path_contains_semicolon()
    {
        var dir = Path.Combine(_root, "dir;semi");
        var factory = new SqliteConnectionFactory(Path.Combine(dir, "qpn.db"));
        var repository = new SqliteQpnRepository(factory);
        await repository.EnsureSchemaAsync();

        var backupPath = await factory.BackupAsync();

        Assert.True(File.Exists(backupPath));
    }
}