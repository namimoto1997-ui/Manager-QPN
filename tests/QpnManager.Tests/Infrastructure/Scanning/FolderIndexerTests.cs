using QpnManager.Application.Scanning;
using QpnManager.Infrastructure.Files;
using Xunit;

namespace QpnManager.Tests.Infrastructure.Scanning;

public sealed class FolderIndexerTests
{
    [Fact]
    public async Task Recursive_scan_indexes_nested_files_and_never_touches_the_sources()
    {
        using var harness = new ScanTestHarness();
        var qpnFile = harness.Write("261130004.pptx", "payload A");
        harness.Write(Path.Combine("sub", "261121001.xlsx"), "payload B");
        harness.Write(Path.Combine("sub", "deep", "261122001.pptx"), "payload C");

        var before = new FileInfo(qpnFile);
        var lengthBefore = before.Length;
        var writeBefore = before.LastWriteTimeUtc;

        var summary = await harness.ScanAsync();

        Assert.False(summary.RootMissing);
        Assert.Equal(3, summary.Discovered);
        Assert.Equal(3, summary.Added);
        Assert.Equal(0, summary.Unchanged);
        Assert.Equal(0, summary.Unstable);

        var rows = await harness.RowsAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.True(row.IsAvailable);
            Assert.Equal(64, row.Sha256!.Length);
            Assert.NotNull(row.ModifiedAt);
        });

        var indexed = rows.Single(r => r.Path == qpnFile);
        Assert.Equal("261130004.pptx", indexed.FileName);
        Assert.Equal(".pptx", indexed.Extension);

        // NFR-04: a scan must not modify the document it reads.
        var after = new FileInfo(qpnFile);
        Assert.Equal(lengthBefore, after.Length);
        Assert.Equal(writeBefore, after.LastWriteTimeUtc);
        Assert.Equal("payload A", await File.ReadAllTextAsync(qpnFile));
    }

    [Fact]
    public async Task Office_lock_files_and_partial_downloads_are_not_indexed()
    {
        using var harness = new ScanTestHarness();
        harness.Write("~$261130004.pptx", "owner file");
        harness.Write("261121001.xlsx.partial", "half a download");
        harness.Write("261130004.pptx", "real document");

        var summary = await harness.ScanAsync();

        Assert.Equal(2, summary.TemporarySkipped);
        var rows = await harness.RowsAsync();
        Assert.Single(rows);
        Assert.Equal("261130004.pptx", rows[0].FileName);
    }

    [Fact]
    public async Task Second_scan_reads_no_content_and_a_changed_file_is_re_fingerprinted()
    {
        using var harness = new ScanTestHarness();
        var first = harness.Write("261130004.pptx", "v1");
        harness.Write("261121001.xlsx", "v1");
        await harness.ScanAsync();
        Assert.Equal(2, harness.Source.HashCalls);

        var warm = await harness.ScanAsync();

        Assert.Equal(2, harness.Source.HashCalls);
        Assert.Equal(2, warm.Unchanged);
        Assert.Equal(0, warm.ChangedCount);

        File.WriteAllText(first, "v2 with different content");
        var afterChange = await harness.ScanAsync();

        Assert.Equal(3, harness.Source.HashCalls);
        Assert.Equal(1, afterChange.Updated);
        Assert.Equal(1, afterChange.Unchanged);
    }

    [Fact]
    public async Task Rename_updates_the_existing_row_and_keeps_its_identity()
    {
        using var harness = new ScanTestHarness();
        var source = harness.Write("261130004.pptx", "same bytes");
        await harness.ScanAsync();

        var original = await harness.RowAsync(source);
        Assert.NotNull(original);

        var target = Path.Combine(harness.DocsPath, "261130004_v2.pptx");
        File.Move(source, target);

        var summary = await harness.ScanAsync();

        Assert.Equal(1, summary.Renamed);
        Assert.Equal(0, summary.Added);
        Assert.Equal(0, summary.MarkedUnavailable);
        Assert.Equal(1, summary.Discovered);

        var moved = await harness.RowAsync(target);
        Assert.NotNull(moved);
        Assert.Equal(original!.Id, moved!.Id);
        Assert.Equal(original.Sha256, moved.Sha256);
        Assert.Null(await harness.RowAsync(source));
        Assert.Single(await harness.RowsAsync());
    }

    [Fact]
    public async Task Deleted_file_is_kept_as_unavailable_and_reappears_when_restored()
    {
        using var harness = new ScanTestHarness();
        var path = harness.Write("261130004.pptx", "document");
        await harness.ScanAsync();
        var row = await harness.RowAsync(path);

        File.Delete(path);
        var deleted = await harness.ScanAsync();

        Assert.Equal(1, deleted.MarkedUnavailable);
        Assert.Equal(0, deleted.Discovered);
        var gone = await harness.RowAsync(path);
        Assert.NotNull(gone);
        Assert.Equal(row!.Id, gone!.Id);
        Assert.False(gone.IsAvailable);

        File.WriteAllText(path, "document");
        var restored = await harness.ScanAsync();

        var back = await harness.RowAsync(path);
        Assert.True(back!.IsAvailable);
        Assert.Equal(row.Id, back.Id);
        Assert.Equal(1, restored.Updated);
    }

    [Fact]
    public async Task Copy_is_not_mistaken_for_a_rename()
    {
        using var harness = new ScanTestHarness();
        var original = harness.Write("261130004.pptx", "shared bytes");
        await harness.ScanAsync();

        var copy = Path.Combine(harness.DocsPath, "261130004 - copy.pptx");
        File.Copy(original, copy);

        var summary = await harness.ScanAsync();

        Assert.Equal(1, summary.Added);
        Assert.Equal(0, summary.Renamed);
        Assert.Equal(2, (await harness.RowsAsync()).Count);
    }

    [Fact]
    public async Task Non_recursive_scan_ignores_subfolders()
    {
        using var harness = new ScanTestHarness();
        harness.Write("261130004.pptx", "top");
        harness.Write(Path.Combine("sub", "261121001.pptx"), "nested");

        var summary = await harness.ScanAsync(recursive: false);

        Assert.Equal(1, summary.Discovered);
        Assert.Single(await harness.RowsAsync());
    }

    [Fact]
    public async Task Missing_root_folder_is_reported_and_the_index_is_preserved()
    {
        using var harness = new ScanTestHarness();
        harness.Write("261130004.pptx", "document");
        await harness.ScanAsync();

        var vanishedRoot = Path.Combine(harness.Root, "unplugged-drive");
        var summary = await harness.Indexer.ScanAsync(vanishedRoot, ScanOptions.Immediate);

        Assert.True(summary.RootMissing);
        Assert.Equal(0, summary.ChangedCount);
        Assert.NotNull(await harness.RowAsync(Path.Combine(harness.DocsPath, "261130004.pptx")));
    }

    [Fact]
    public async Task New_file_younger_than_the_stability_window_is_deferred()
    {
        using var harness = new ScanTestHarness(TimeSpan.FromHours(1));
        harness.Write("261130004.pptx", "just written");

        var summary = await harness.ScanAsync();
        Assert.Equal(1, summary.Unstable);
        Assert.Empty(await harness.RowsAsync());

        var settled = await harness.ScanAsync(ScanOptions.Immediate);
        Assert.Equal(1, settled.Added);
        Assert.Single(await harness.RowsAsync());
    }

    [Fact]
    public async Task File_still_being_written_is_not_indexed_when_the_stamp_changes_during_hashing()
    {
        using var root = new StubRoot();
        var store = new InMemoryFileIndexStore();
        var source = new StubFileSource { SizeGrowthOnRecheck = 4096 };
        var path = root.File("261130004.pptx");
        source.Files.Add(path);
        source.Stamps[path] = new FileStamp(1024, DateTimeOffset.UtcNow.AddMinutes(-5));

        var indexer = new FolderIndexer(store, source, options: ScanOptions.Immediate);
        var summary = await indexer.ScanAsync(root.Path, ScanOptions.Immediate);

        Assert.Equal(1, summary.Unstable);
        Assert.Equal(0, summary.Added);
        Assert.Empty(store.Rows);
    }

    [Fact]
    public async Task Locked_file_is_recorded_as_unavailable_without_a_hash()
    {
        using var root = new StubRoot();
        var store = new InMemoryFileIndexStore();
        var source = new StubFileSource { HashFails = true };
        var path = root.File("261130004.xlsx");
        source.Files.Add(path);
        source.Stamps[path] = new FileStamp(2048, DateTimeOffset.UtcNow.AddMinutes(-5));

        var indexer = new FolderIndexer(store, source, options: ScanOptions.Immediate);
        var summary = await indexer.ScanAsync(root.Path, ScanOptions.Immediate);

        Assert.Equal(1, summary.Locked);
        var row = Assert.Single(store.Rows);
        Assert.False(row.IsAvailable);
        Assert.Null(row.Sha256);
        Assert.Equal(2048, row.SizeBytes);
    }

    [Fact]
    public async Task Real_file_held_with_FileShare_None_is_indexed_as_unavailable()
    {
        using var harness = new ScanTestHarness();
        var path = harness.Write("261130004.xlsx", "open in Excel");

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var summary = await harness.ScanAsync();
            Assert.Equal(1, summary.Locked);

            var row = await harness.RowAsync(path);
            Assert.NotNull(row);
            Assert.False(row!.IsAvailable);
        }

        var released = await harness.ScanAsync();
        var available = await harness.RowAsync(path);
        Assert.True(available!.IsAvailable);
        Assert.Equal(1, released.Updated);
        Assert.Equal(64, available.Sha256!.Length);
    }

    /// <summary>A real, empty folder so the indexer accepts the root while the stub supplies the files.</summary>
    private sealed class StubRoot : IDisposable
    {
        public StubRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qpn-stub-scan", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string File(string name) => System.IO.Path.Combine(Path, name);

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
