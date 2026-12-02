using Microsoft.Data.Sqlite;
using QpnManager.Application.Matching;
using QpnManager.Infrastructure.Matching;
using Xunit;

namespace QpnManager.Tests.Infrastructure.Scanning;

public sealed class ManualLinkServiceTests
{
    [Fact]
    public async Task Confirming_a_candidate_creates_a_confirmed_link_and_removes_the_candidate()
    {
        using var harness = new ScanTestHarness();
        harness.Write("261130004-VOC.pptx", "countermeasure");
        await harness.ScanAsync();
        await harness.ImportQpnAsync("261130004");

        await harness.CreateMatchingService().IndexAllAsync();
        var candidate = Assert.Single(await harness.MatchingStore.ListCandidatesAsync());
        var service = new ManualLinkService(harness.MatchingStore);

        await service.ConfirmAsync(candidate.QpnId, candidate.FileIndexId, "reviewer", "manual match");

        Assert.Empty(await harness.MatchingStore.ListCandidatesAsync());
        var link = Assert.Single(await harness.LinksAsync());
        Assert.True(link.Confirmed);
        Assert.Equal("261130004", link.QpnCode);
        Assert.Equal("261130004-VOC.pptx", link.FileName);

        var actions = await HistoryActionsAsync(harness);
        Assert.Contains("Confirmed", actions);
    }

    [Fact]
    public async Task Confirmed_link_survives_reindexing_by_the_automatic_matcher()
    {
        using var harness = new ScanTestHarness();
        harness.Write("261130004-VOC.pptx", "countermeasure");
        await harness.ScanAsync();
        await harness.ImportQpnAsync("261130004");

        await harness.CreateMatchingService().IndexAllAsync();
        var candidate = Assert.Single(await harness.MatchingStore.ListCandidatesAsync());
        await new ManualLinkService(harness.MatchingStore).ConfirmAsync(candidate.QpnId, candidate.FileIndexId, "reviewer");

        await harness.CreateMatchingService().IndexAllAsync();

        var link = Assert.Single(await harness.LinksAsync());
        Assert.True(link.Confirmed);
    }

    [Fact]
    public async Task Rejecting_a_candidate_records_history_and_removes_it()
    {
        using var harness = new ScanTestHarness();
        harness.Write("261130004-VOC.pptx", "countermeasure");
        await harness.ScanAsync();
        await harness.ImportQpnAsync("261130004");

        await harness.CreateMatchingService().IndexAllAsync();
        var candidate = Assert.Single(await harness.MatchingStore.ListCandidatesAsync());

        await new ManualLinkService(harness.MatchingStore).RejectAsync(candidate.QpnId, candidate.FileIndexId, "reviewer", "not the same document");

        Assert.Empty(await harness.MatchingStore.ListCandidatesAsync());
        Assert.Empty(await harness.LinksAsync());
        var actions = await HistoryActionsAsync(harness);
        Assert.Contains("Rejected", actions);
    }

    [Fact]
    public async Task Unlinking_removes_the_link_and_records_history()
    {
        using var harness = new ScanTestHarness();
        harness.Write("261130004.pptx", "qpn document");
        await harness.ScanAsync();
        await harness.ImportQpnAsync("261130004");

        await harness.CreateMatchingService().IndexAllAsync();
        Assert.Single(await harness.LinksAsync());

        var linkRow = await FirstLinkAsync(harness);
        await new ManualLinkService(harness.MatchingStore).UnlinkAsync(linkRow.QpnId, linkRow.FileId, "reviewer", "wrong document");

        Assert.Empty(await harness.LinksAsync());
        var actions = await HistoryActionsAsync(harness);
        Assert.Contains("Unlinked", actions);
    }

    private static async Task<IReadOnlyList<string>> HistoryActionsAsync(ScanTestHarness harness)
    {
        await using var connection = await harness.Factory.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT action FROM matching_history ORDER BY id;";
        var actions = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            actions.Add(reader.GetString(0));
        }

        return actions;
    }

    private static async Task<(long QpnId, long FileId)> FirstLinkAsync(ScanTestHarness harness)
    {
        await using var connection = await harness.Factory.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT qpn_id, file_index_id FROM qpn_file_links LIMIT 1;";
        await using var reader = await cmd.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetInt64(0), reader.GetInt64(1));
    }
}