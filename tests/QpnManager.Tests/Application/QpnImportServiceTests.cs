using QpnManager.Application.Import;
using QpnManager.Domain.Qpn;
using QpnManager.Tests.Support;
using Xunit;

namespace QpnManager.Tests.Application;

public sealed class QpnImportServiceTests
{
    private readonly FakeQpnRepository _repository = new();
    private QpnImportService CreateService() => new(_repository);

    [Fact]
    public async Task Paste_preview_classifies_every_row()
    {
        var preview = await CreateService().PreviewPasteAsync("""
            Mã QPN
            261130004-VOC
            261121001
            261121001
            not-a-code

            """);

        Assert.Equal(5, preview.TotalCount);
        Assert.Equal(QpnImportRowStatus.Ignored, preview.Rows[0].Status); // header
        Assert.Equal(QpnImportRowStatus.New, preview.Rows[1].Status);
        Assert.Equal(QpnImportRowStatus.New, preview.Rows[2].Status);
        Assert.Equal(QpnImportRowStatus.DuplicateInBatch, preview.Rows[3].Status);
        Assert.Equal(QpnImportRowStatus.Invalid, preview.Rows[4].Status);
        Assert.Equal(2, preview.NewCount);
    }

    [Fact]
    public async Task Tab_separated_excel_paste_is_split_into_cells()
    {
        var preview = await CreateService().PreviewPasteAsync("261130004\t261121001\t261130004-VOC");
        Assert.Equal(3, preview.NewCount);
    }

    [Fact]
    public async Task Existing_codes_are_reported_and_never_overwritten()
    {
        _repository.Seed(QpnIdentifier.Parse("261130004-VOC"), note: "approved countermeasure");
        var service = CreateService();

        var preview = await service.PreviewPasteAsync("261130004-VOC\n261121001");
        Assert.Equal(1, preview.ExistingCount);
        Assert.Equal(QpnImportRowStatus.AlreadyExists, preview.Rows[0].Status);

        var result = await service.CommitAsync(preview);

        Assert.Equal(1, result.Inserted);
        Assert.Equal("approved countermeasure", _repository.Notes["261130004-VOC"]);
        Assert.Equal(2, await _repository.CountAsync());
    }

    [Fact]
    public async Task Commit_is_append_only_and_idempotent()
    {
        var service = CreateService();
        var first = await service.CommitAsync(await service.PreviewPasteAsync("261121001"));
        Assert.Equal(1, first.Inserted);

        var secondPreview = await service.PreviewPasteAsync("261121001");
        var second = await service.CommitAsync(secondPreview);

        Assert.Equal(0, second.Inserted);
        Assert.Equal(1, secondPreview.ExistingCount);
        Assert.Equal(1, await _repository.CountAsync());
        Assert.Equal(2, _repository.Batches.Count); // both imports recorded in history
    }

    [Fact]
    public async Task Commit_rechecks_existence_to_prevent_races()
    {
        var service = CreateService();
        var preview = await service.PreviewPasteAsync("261130004");
        Assert.Equal(1, preview.NewCount);

        // Simulate another import inserting the code between preview and commit.
        _repository.Seed(QpnIdentifier.Parse("261130004"), note: "inserted by other session");

        var result = await service.CommitAsync(preview);

        Assert.Equal(0, result.Inserted);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(1, await _repository.CountAsync());
        Assert.Equal("inserted by other session", _repository.Notes["261130004"]);
    }

    [Fact]
    public async Task Invalid_and_duplicate_rows_are_counted_in_the_batch_summary()
    {
        var service = CreateService();
        var preview = await service.PreviewPasteAsync("261130004\n261130004\nzzz\n261121001");
        var result = await service.CommitAsync(preview);

        Assert.Equal(2, result.Inserted);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(1, result.Invalid);
    }

    [Fact]
    public async Task Empty_paste_produces_empty_preview()
    {
        var preview = await new QpnImportService(_repository).PreviewPasteAsync("   ");
        Assert.Empty(preview.Rows);
        Assert.False(preview.HasNewCodes);
    }
}
