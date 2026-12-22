using Microsoft.Data.Sqlite;
using QpnManager.Application.Import;
using QpnManager.Domain.Qpn;
using QpnManager.Infrastructure.Sqlite;
using Xunit;

namespace QpnManager.Tests.Infrastructure;

public sealed class SqliteRepositoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qpn-desk-tests", Guid.NewGuid().ToString("N"));
    private readonly SqliteConnectionFactory _factory;
    private readonly SqliteQpnRepository _repository;

    public SqliteRepositoryTests()
    {
        Directory.CreateDirectory(_root);
        _factory = new SqliteConnectionFactory(Path.Combine(_root, "data", "qpn-test.db"));
        _repository = new SqliteQpnRepository(_factory);
        _repository.EnsureSchemaAsync().GetAwaiter().GetResult();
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
            // Temp cleanup must never fail a test run.
        }
    }

    [Fact]
    public async Task Migration_sets_version_and_creates_all_module_tables()
    {
        await using var connection = await _factory.OpenAsync();
        await using var version = connection.CreateCommand();
        version.CommandText = "PRAGMA user_version;";
        Assert.Equal(SqliteMigrations.LatestVersion, Convert.ToInt32(await version.ExecuteScalarAsync()));

        var expected = new[]
        {
            "qpn_records", "qpn_metadata", "file_index", "qpn_file_links", "document_versions",
            "document_content", "document_chunks", "document_embeddings", "matching_candidates",
            "matching_history", "deadlines", "workflow_history", "watch_folders", "import_batches",
            "import_batch_items", "preview_cache", "ocr_cache", "processing_jobs", "activity_logs",
            "backup_history", "app_settings",
        };

        foreach (var table in expected)
        {
            await using var check = connection.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = $name;";
            check.Parameters.AddWithValue("$name", table);
            Assert.Equal(1, Convert.ToInt32(await check.ExecuteScalarAsync()));
        }

        await using var fts = connection.CreateCommand();
        fts.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'document_fts';";
        Assert.Equal(1, Convert.ToInt32(await fts.ExecuteScalarAsync()));
    }

    [Fact]
    public async Task Migration_is_idempotent()
        => Assert.Equal(SqliteMigrations.LatestVersion, await _repository.EnsureSchemaAsync());

    [Fact]
    public async Task Wal_mode_is_enabled()
    {
        await using var connection = await _factory.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode;";
        Assert.Equal("wal", Convert.ToString(await cmd.ExecuteScalarAsync())!.ToLowerInvariant());
    }

    [Fact]
    public async Task Insert_and_find_roundtrip_preserves_suffix_identity()
    {
        var imported = await _repository.StartImportBatchAsync("unit-test", DateTimeOffset.UtcNow);
        var id = await _repository.AddQpnAsync(QpnIdentifier.Parse("261130004-VOC"), imported, DateTimeOffset.UtcNow);

        var record = await _repository.FindAsync("261130004-VOC");
        Assert.NotNull(record);
        Assert.Equal(id, record!.Id);
        Assert.Equal("261130004", record.Identifier.NumericPart);
        Assert.Equal("VOC", record.Identifier.Suffix);
        Assert.Equal(QpnWorkflowStatus.New, record.Status);

        Assert.Null(await _repository.FindAsync("261130004"));
    }

    [Fact]
    public async Task Duplicate_insert_does_not_modify_existing_record()
    {
        var batch = await _repository.StartImportBatchAsync("unit-test", DateTimeOffset.UtcNow);
        var id = await _repository.AddQpnAsync(QpnIdentifier.Parse("261121001"), batch, DateTimeOffset.UtcNow);
        var again = await _repository.AddQpnAsync(QpnIdentifier.Parse("261121001"), batch, DateTimeOffset.UtcNow);

        Assert.Equal(id, again);
        Assert.Equal(1, await _repository.CountAsync());
    }

    [Fact]
    public async Task Existing_code_lookup_handles_large_batches()
    {
        var batch = await _repository.StartImportBatchAsync("bulk", DateTimeOffset.UtcNow);
        var codes = Enumerable.Range(0, 900).Select(i => (260000000 + i).ToString()).ToList();
        foreach (var code in codes)
        {
            await _repository.AddQpnAsync(QpnIdentifier.Parse(code), batch, DateTimeOffset.UtcNow);
        }

        var lookup = await _repository.GetExistingCodesAsync([.. codes.Take(10), "999999999"]);
        Assert.Equal(10, lookup.Count);
        Assert.DoesNotContain("999999999", lookup);
    }

    [Fact]
    public async Task Record_details_roundtrip_only_updates_detail_columns()
    {
        var batch = await _repository.StartImportBatchAsync("details", DateTimeOffset.UtcNow);
        await _repository.AddQpnAsync(QpnIdentifier.Parse("261130004"), batch, DateTimeOffset.UtcNow);

        var empty = await _repository.GetDetailsAsync("261130004");
        Assert.NotNull(empty);
        Assert.Null(empty!.Model);

        var details = new QpnRecordDetails(
            "A-100", "PN-77", "Khách hàng A", "Lắp ráp",
            new DateOnly(2026, 11, 21), "Nứt", 3, "Dụng cụ mòn", "Thay dụng cụ định kỳ");
        await _repository.SaveDetailsAsync("261130004", details, DateTimeOffset.UtcNow);

        var loaded = await _repository.GetDetailsAsync("261130004");
        Assert.Equal(details, loaded);
        var overview = await new QpnManager.Infrastructure.Workspace.SqliteWorkspaceStore(_factory).ListOverviewAsync();
        Assert.Equal(details.Improvement, overview.Single(x => x.Code == "261130004").Improvement);

        var record = await _repository.FindAsync("261130004");
        Assert.NotNull(record);
        Assert.Null(record!.Note);
        Assert.Null(await _repository.GetDetailsAsync("999999999"));
    }

    [Fact]
    public async Task Import_service_and_repository_persist_daily_list()
    {
        var service = new QpnImportService(_repository);
        var preview = await service.PreviewPasteAsync("261130004-VOC\n261121001");
        var result = await service.CommitAsync(preview);

        Assert.Equal(2, result.Inserted);
        Assert.Equal(2, await _repository.CountAsync());
        Assert.NotNull(await _repository.FindAsync("261121001"));
    }

    [Fact]
    public async Task Large_import_is_persisted_by_one_batched_call()
    {
        var service = new QpnImportService(_repository);
        var codes = Enumerable.Range(0, 5_000).Select(i => (261_000_000 + i).ToString()).ToList();

        var preview = await service.PreviewAsync(codes, "bulk-5000");
        var result = await service.CommitAsync(preview);

        Assert.Equal(5_000, result.Inserted);
        Assert.Equal(0, result.Skipped);
        Assert.Equal(5_000, result.InsertedCodes.Count);
        Assert.Equal(5_000, await _repository.CountAsync());
        Assert.Equal(5_000, await CountBatchItemsAsync());
        Assert.NotNull(await _repository.FindAsync("261004999"));
    }

    [Fact]
    public async Task Batch_insert_honours_its_size_parameter_without_truncating_rows()
    {
        var batch = await _repository.StartImportBatchAsync("chunked", DateTimeOffset.UtcNow);
        var identifiers = Enumerable.Range(0, 10)
            .Select(i => QpnIdentifier.Parse((261_500_000 + i).ToString()))
            .ToList();

        var inserted = await _repository.AddQpnBatchAsync(identifiers, batch, DateTimeOffset.UtcNow, batchSize: 3);

        Assert.Equal(10, inserted.Count);
        Assert.Equal(10, await _repository.CountAsync());
        Assert.Equal(10, await CountBatchItemsAsync());
    }

    [Fact]
    public async Task Batch_insert_skips_existing_codes_and_reports_only_new_ones()
    {
        var batch = await _repository.StartImportBatchAsync("mixed", DateTimeOffset.UtcNow);
        await _repository.AddQpnAsync(QpnIdentifier.Parse("261600001"), batch, DateTimeOffset.UtcNow);

        var inserted = await _repository.AddQpnBatchAsync(
            [QpnIdentifier.Parse("261600001"), QpnIdentifier.Parse("261600002")],
            batch,
            DateTimeOffset.UtcNow);

        Assert.Equal(["261600002"], inserted);
        Assert.Equal(2, await _repository.CountAsync());
        Assert.Equal(2, await CountBatchItemsAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Batch_insert_rejects_a_non_positive_batch_size(int size)
        => await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _repository.AddQpnBatchAsync(
            [QpnIdentifier.Parse("261700001")],
            1,
            DateTimeOffset.UtcNow,
            size));

    private async Task<int> CountBatchItemsAsync()
    {
        await using var connection = await _factory.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM import_batch_items;";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }
}
