using QpnManager.Application.Scanning;
using QpnManager.Infrastructure.Scanning;
using Xunit;

namespace QpnManager.Tests.Infrastructure.Scanning;

public sealed class FolderWatcherTests
{
    [Fact]
    public async Task Watcher_indexes_new_files_and_coalesces_the_burst_into_few_batches()
    {
        using var harness = new ScanTestHarness();
        await harness.ScanAsync();

        var batches = 0;
        var errors = new List<Exception>();

        using var watcher = new FolderWatcher(
            harness.DocsPath,
            recursive: true,
            debounce: TimeSpan.FromMilliseconds(250),
            handler: async (batch, ct) =>
            {
                Interlocked.Increment(ref batches);
                await harness.Indexer.ScanAsync(batch.RootPath, ScanOptions.Immediate, ct);
            },
            onError: ex => errors.Add(ex));

        watcher.Start();
        for (var i = 0; i < 5; i++)
        {
            harness.Write($"26113000{i}.pptx", "content " + i);
        }

        await WaitUntilAsync(async () => (await harness.RowsAsync()).Count == 5, TimeSpan.FromSeconds(20));

        var rows = await harness.RowsAsync();
        Assert.Equal(5, rows.Count);
        Assert.All(rows, row => Assert.True(row.IsAvailable));
        Assert.Empty(errors);

        // Coalescing: five writes must not produce five scans (FR-501).
        Assert.InRange(batches, 1, 4);
        Assert.True(watcher.CompletedBatches >= 1);
    }

    [Fact]
    public async Task Watcher_records_a_deleted_file_as_unavailable()
    {
        using var harness = new ScanTestHarness();
        var path = harness.Write("261130004.pptx", "document");
        await harness.ScanAsync();

        var sawFullRescan = false;
        using var watcher = new FolderWatcher(
            harness.DocsPath,
            recursive: true,
            debounce: TimeSpan.FromMilliseconds(250),
            handler: async (batch, ct) =>
            {
                if (batch.RequiresFullRescan)
                {
                    sawFullRescan = true;
                }

                await harness.Indexer.ScanAsync(batch.RootPath, ScanOptions.Immediate, ct);
            });

        watcher.Start();
        File.Delete(path);

        await WaitUntilAsync(
            async () => (await harness.RowAsync(path)) is { IsAvailable: false },
            TimeSpan.FromSeconds(20));

        var row = await harness.RowAsync(path);
        Assert.NotNull(row);
        Assert.False(row!.IsAvailable);
        Assert.True(sawFullRescan);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"Condition was not met within {timeout}.");
    }
}
