using QpnManager.Application.Matching;
using Xunit;

namespace QpnManager.Tests.Infrastructure.Scanning;

public sealed class MatchingIndexServiceTests
{
    [Fact]
    public async Task Exact_links_are_recorded_and_suffix_never_links_to_the_plain_code()
    {
        using var harness = new ScanTestHarness();
        harness.Write("261130004.pptx", "qpn document");
        harness.Write("261130004-VOC.pptx", "countermeasure");
        harness.Write("261130004-Review.pptx", "review deck");
        harness.Write("notes.pptx", "unrelated");

        await harness.ScanAsync();
        await harness.ImportQpnAsync("261130004", "261130004-VOC");

        var summary = await harness.CreateMatchingService().IndexAllAsync();

        Assert.Equal(4, summary.FilesScanned);
        Assert.Equal(3, summary.ExactLinks);
        Assert.Equal(0, summary.Candidates);
        Assert.Equal(1, summary.UnlinkedFiles);

        var links = await harness.LinksAsync();
        Assert.Equal(
            [
                ("261130004", "261130004-Review.pptx", false),
                ("261130004", "261130004.pptx", false),
                ("261130004-VOC", "261130004-VOC.pptx", false),
            ],
            links);

        // FR-602/NFR-05: the suffixed document must never be auto-linked to the plain code.
        Assert.DoesNotContain(links, l => l is { QpnCode: "261130004", FileName: "261130004-VOC.pptx" });
    }

    [Fact]
    public async Task Suffix_mismatch_is_a_candidate_only()
    {
        using var harness = new ScanTestHarness();
        harness.Write("261130004-VOC.pptx", "countermeasure");
        await harness.ScanAsync();
        await harness.ImportQpnAsync("261130004");

        var summary = await harness.CreateMatchingService().IndexAllAsync();

        Assert.Equal(0, summary.ExactLinks);
        Assert.Equal(1, summary.Candidates);
        Assert.Empty(await harness.LinksAsync());
        Assert.Equal(1, await harness.CandidateCountAsync());
    }

    [Fact]
    public async Task Re_indexing_is_idempotent_and_keeps_confirmed_links()
    {
        using var harness = new ScanTestHarness();
        harness.Write("261130004.pptx", "qpn document");
        await harness.ScanAsync();
        await harness.ImportQpnAsync("261130004");

        var service = harness.CreateMatchingService();
        await service.IndexAllAsync();
        await service.IndexAllAsync();
        Assert.Single(await harness.LinksAsync());

        await harness.ExecuteAsync("UPDATE qpn_file_links SET is_confirmed = 1, confirmed_at = '2026-12-02T00:00:00.0000000+00:00';");
        await service.IndexAllAsync();

        var links = await harness.LinksAsync();
        Assert.Single(links);
        Assert.True(links[0].Confirmed);
    }

    [Fact]
    public async Task Rename_moves_the_document_to_a_new_identity_without_a_stale_link()
    {
        using var harness = new ScanTestHarness();
        var path = harness.Write("261130004.pptx", "qpn document");
        await harness.ScanAsync();
        await harness.ImportQpnAsync("261130004", "261130004-VOC");

        var service = harness.CreateMatchingService();
        await service.IndexAllAsync();
        Assert.Single(await harness.LinksAsync());

        var moved = Path.Combine(harness.DocsPath, "261130004-VOC.pptx");
        File.Move(path, moved);
        var scan = await harness.ScanAsync();
        var afterMove = await service.IndexAllAsync();

        // The indexer recognised the rename, so the row keeps its id and the link follows it to the VOC code.
        Assert.Equal(1, scan.Renamed);
        Assert.Equal(1, afterMove.ExactLinks);

        var links = await harness.LinksAsync();
        var link = Assert.Single(links);
        Assert.Equal("261130004-VOC", link.QpnCode);
        Assert.Equal("261130004-VOC.pptx", link.FileName);
    }

    [Fact]
    public async Task Confirmed_link_survives_a_rename_that_breaks_the_automatic_match()
    {
        using var harness = new ScanTestHarness();
        var path = harness.Write("261130004.pptx", "qpn document");
        await harness.ScanAsync();
        await harness.ImportQpnAsync("261130004");

        var service = harness.CreateMatchingService();
        await service.IndexAllAsync();
        await harness.ExecuteAsync("UPDATE qpn_file_links SET is_confirmed = 1;");

        var moved = Path.Combine(harness.DocsPath, "261130004-VOC.pptx");
        File.Move(path, moved);
        await harness.ScanAsync();
        var afterMove = await service.IndexAllAsync();

        // A human confirmed this link; the matcher must not drop it even though the name changed (D-008).
        Assert.Equal(0, afterMove.ExactLinks);
        var link = Assert.Single(await harness.LinksAsync());
        Assert.Equal("261130004", link.QpnCode);
        Assert.True(link.Confirmed);
    }
}
