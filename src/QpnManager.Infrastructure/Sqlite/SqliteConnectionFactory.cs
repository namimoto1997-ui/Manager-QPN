using Microsoft.Data.Sqlite;

namespace QpnManager.Infrastructure.Sqlite;

/// <summary>Creates connections to the local SQLite database (WAL mode, foreign keys enforced).</summary>
public sealed class SqliteConnectionFactory
{
    public SqliteConnectionFactory(string databasePath, int busyTimeoutMs = 5000)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
        {
            throw new ArgumentException("A database path is required.", nameof(databasePath));
        }

        if (busyTimeoutMs < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(busyTimeoutMs), "Busy timeout cannot be negative.");
        }

        DatabasePath = Path.GetFullPath(databasePath);
        BusyTimeoutMs = busyTimeoutMs;
        ConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
            Pooling = true,
        }.ToString();
    }

    public string DatabasePath { get; }

    public int BusyTimeoutMs { get; }

    public string ConnectionString { get; }

    public async Task<SqliteConnection> OpenAsync(CancellationToken ct = default)
    {
        var directory = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(ct);

        // A busy database must wait for the writer instead of failing immediately; this is what
        // keeps a scan or import from surfacing SQLITE_BUSY to the user.
        await using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = $"PRAGMA busy_timeout = {BusyTimeoutMs};";
            await pragma.ExecuteNonQueryAsync(ct);
        }

        return connection;
    }

    /// <summary>
    /// Creates a consistent snapshot of the current database in a <c>backups</c> folder next to it.
    /// Uses the SQLite backup API so WAL contents are included.
    /// </summary>
    public async Task<string> BackupAsync(CancellationToken ct = default)
    {
        var directory = Path.GetDirectoryName(DatabasePath);
        if (string.IsNullOrEmpty(directory))
        {
            directory = Directory.GetCurrentDirectory();
        }

        var backupDirectory = Path.Combine(directory, "backups");
        Directory.CreateDirectory(backupDirectory);

        var backupPath = Path.Combine(
            backupDirectory,
            $"{Path.GetFileNameWithoutExtension(DatabasePath)}.{DateTimeOffset.UtcNow:yyyyMMddHHmmssfff}.bak");

        var backupConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = backupPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString();

        await using var destination = new SqliteConnection(backupConnectionString);
        await destination.OpenAsync(ct);

        await using var source = await OpenAsync(ct);
        source.BackupDatabase(destination);
        await destination.CloseAsync();

        return backupPath;
    }
}
