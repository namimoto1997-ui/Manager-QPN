using Microsoft.Data.Sqlite;
using QpnManager.Application.Scanning;
using QpnManager.Infrastructure.Sqlite;

namespace QpnManager.Infrastructure.Scanning;

/// <summary>SQLite implementation of <see cref="IWatchFolderStore"/> (table <c>watch_folders</c>).</summary>
public sealed class SqliteWatchFolderStore : IWatchFolderStore
{
    private readonly SqliteConnectionFactory _factory;

    public SqliteWatchFolderStore(SqliteConnectionFactory factory)
        => _factory = factory ?? throw new ArgumentNullException(nameof(factory));

    public Task<IReadOnlyList<WatchFolder>> ListEnabledAsync(CancellationToken ct = default)
        => ListAsync("WHERE is_enabled = 1 ORDER BY path", ct);

    public Task<IReadOnlyList<WatchFolder>> ListAllAsync(CancellationToken ct = default)
        => ListAsync("ORDER BY path", ct);

    public async Task<long> AddAsync(string path, string kind, bool recursive, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO watch_folders(path, kind, recursive, is_enabled, created_at)
            VALUES ($path, $kind, $recursive, 1, $created)
            ON CONFLICT(path) DO UPDATE SET kind = excluded.kind, recursive = excluded.recursive, is_enabled = 1;
            SELECT id FROM watch_folders WHERE path = $path;
            """;
        cmd.Parameters.AddWithValue("$path", PathSemantics.Normalize(path));
        cmd.Parameters.AddWithValue("$kind", string.IsNullOrWhiteSpace(kind) ? "Qpn" : kind);
        cmd.Parameters.AddWithValue("$recursive", recursive ? 1 : 0);
        cmd.Parameters.AddWithValue("$created", DateTimeOffset.UtcNow.ToString("O"));
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }

    public async Task SetEnabledAsync(long id, bool isEnabled, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE watch_folders SET is_enabled = $enabled WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$enabled", isEnabled ? 1 : 0);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task RemoveAsync(long id, CancellationToken ct = default)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM watch_folders WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<IReadOnlyList<WatchFolder>> ListAsync(string clause, CancellationToken ct)
    {
        await using var connection = await _factory.OpenAsync(ct);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"SELECT id, path, kind, recursive, is_enabled FROM watch_folders {clause};";

        var folders = new List<WatchFolder>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            folders.Add(new WatchFolder(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetInt64(3) != 0,
                reader.GetInt64(4) != 0));
        }

        return folders;
    }
}
