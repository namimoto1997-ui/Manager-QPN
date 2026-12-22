using Microsoft.Data.Sqlite;
using QpnManager.Application.Import;
using QpnManager.Domain.Qpn;
using QpnManager.Infrastructure.Sqlite;
using Xunit;

namespace QpnManager.Tests.Infrastructure;

public sealed class ImportUndoTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qpn-desk-undo", Guid.NewGuid().ToString("N"));
    private readonly SqliteConnectionFactory _factory;
    private readonly SqliteQpnRepository _repository;
    private readonly QpnImportService _service;

    public ImportUndoTests()
    {
        Directory.CreateDirectory(_root);
        _factory = new SqliteConnectionFactory(Path.Combine(_root, "data", "qpn.db"));
        _repository = new SqliteQpnRepository(_factory);
        _repository.EnsureSchemaAsync().GetAwaiter().GetResult();
        _service = new QpnImportService(_repository);
    }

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
    public async Task Undo_deletes_unused_records_and_marks_batch_undone()
    {
        var preview = await _service.PreviewPasteAsync("261130004\n261121001");
        var result = await _service.CommitAsync(preview);

        Assert.Equal(2, await _repository.CountAsync());

        var deleted = await _service.UndoAsync(result.BatchId);

        Assert.Equal(2, deleted);
        Assert.Equal(0, await _repository.CountAsync());

        await using var connection = await _factory.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT status FROM import_batches WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", result.BatchId);
        Assert.Equal("Undone", Convert.ToString(await cmd.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Undo_keeps_records_that_have_a_document_link()
    {
        var preview = await _service.PreviewPasteAsync("261130004\n261121001");
        var result = await _service.CommitAsync(preview);

        await using (var connection = await _factory.OpenAsync())
        {
            await using var file = connection.CreateCommand();
            file.CommandText = "INSERT INTO file_index(path, file_name, extension, size_bytes, last_seen_at) VALUES ('/tmp/x.pptx', 'x.pptx', '.pptx', 1, '2026-01-01T00:00:00Z'); SELECT last_insert_rowid();";
            var fileId = Convert.ToInt64(await file.ExecuteScalarAsync());

            await using var link = connection.CreateCommand();
            link.CommandText = "INSERT INTO qpn_file_links(qpn_id, file_index_id, link_type, is_confirmed, created_at) VALUES ($qpn, $file, 'Qpn', 0, '2026-01-01T00:00:00Z');";
            link.Parameters.AddWithValue("$qpn", (await _repository.FindAsync("261130004"))!.Id);
            link.Parameters.AddWithValue("$file", fileId);
            await link.ExecuteNonQueryAsync();
        }

        var deleted = await _service.UndoAsync(result.BatchId);

        Assert.Equal(1, deleted);
        Assert.Equal(1, await _repository.CountAsync());
        Assert.NotNull(await _repository.FindAsync("261130004"));
        Assert.Null(await _repository.FindAsync("261121001"));
    }

    [Fact]
    public async Task Undo_keeps_records_that_have_structured_details()
    {
        var preview = await _service.PreviewPasteAsync("261130004\n261121001");
        var result = await _service.CommitAsync(preview);

        await _repository.SaveDetailsAsync(
            "261130004",
            new QpnRecordDetails("A-100", null, null, null, null, null, null, null),
            DateTimeOffset.UtcNow);

        var deleted = await _service.UndoAsync(result.BatchId);

        Assert.Equal(1, deleted);
        Assert.Equal(1, await _repository.CountAsync());
        Assert.NotNull(await _repository.FindAsync("261130004"));
        Assert.Null(await _repository.FindAsync("261121001"));
    }

    [Fact]
    public async Task Undo_keeps_records_that_have_deadlines_or_metadata()
    {
        var preview = await _service.PreviewPasteAsync("261130004\n261121001");
        var result = await _service.CommitAsync(preview);
        var qpnId = (await _repository.FindAsync("261130004"))!.Id;

        await using (var connection = await _factory.OpenAsync())
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO deadlines(qpn_id, kind, due_at, state, created_at, updated_at)
                VALUES ($qpn, 'Countermeasure', '2026-12-31T00:00:00Z', 'OnTrack', '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z');
                """;
            cmd.Parameters.AddWithValue("$qpn", qpnId);
            await cmd.ExecuteNonQueryAsync();
        }

        var deleted = await _service.UndoAsync(result.BatchId);

        Assert.Equal(1, deleted);
        Assert.NotNull(await _repository.FindAsync("261130004"));
        Assert.Null(await _repository.FindAsync("261121001"));
    }
}