using QpnManager.Application.Scanning;
using Xunit;

namespace QpnManager.Tests.Infrastructure.Scanning;

/// <summary>
/// T-201/T-204 at service level: one call scans every enabled <c>watch_folders</c> row and writes
/// <c>file_index</c>. These tests run on Linux against temp folders and a real SQLite file.
/// </summary>
public sealed class ScanServiceTests
{
    [Fact]
    public async Task ScanAll_recurses_only_into_folders_registered_as_recursive()
    {
        using var harness = new ScanTestHarness();
        var deep = Path.Combine(harness.Root, "qpn-deep");
        var flat = Path.Combine(harness.Root, "qpn-flat");
        Directory.CreateDirectory(Path.Combine(deep, "2026"));
        Directory.CreateDirectory(Path.Combine(flat, "2026"));

        File.WriteAllText(Path.Combine(deep, "261130004.pptx"), "top");
        File.WriteAllText(Path.Combine(deep, "2026", "261121001.pptx"), "nested");
        File.WriteAllText(Path.Combine(flat, "261122001.pptx"), "top");
        var notScanned = Path.Combine(flat, "2026", "261123001.pptx");
        File.WriteAllText(notScanned, "nested");

        await harness.WatchFolders.AddAsync(deep, "Qpn", recursive: true);
        await harness.WatchFolders.AddAsync(flat, "Qpn", recursive: false);

        var summaries = await harness.CreateScanService().ScanAllAsync();

        Assert.Equal(2, summaries.Count);
        Assert.Equal(2, summaries.Single(s => s.RootPath == Path.GetFullPath(deep)).Discovered);
        Assert.Equal(1, summaries.Single(s => s.RootPath == Path.GetFullPath(flat)).Discovered);

        var rows = await harness.RowsUnderRootAsync(harness.Root);
        Assert.Equal(3, rows.Count);
        Assert.DoesNotContain(rows, r => r.Path == notScanned);
    }

    [Fact]
    public async Task Disabled_folder_is_not_scanned()
    {
        using var harness = new ScanTestHarness();
        var root = Path.Combine(harness.Root, "qpn-disabled");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "261130004.pptx"), "document");

        var id = await harness.WatchFolders.AddAsync(root, "Qpn", recursive: true);
        await harness.WatchFolders.SetEnabledAsync(id, isEnabled: false);

        var summaries = await harness.CreateScanService().ScanAllAsync();

        Assert.Empty(summaries);
        Assert.Empty(await harness.RowsUnderRootAsync(harness.Root));
    }

    [Fact]
    public async Task Temp_files_are_skipped_and_a_locked_file_is_indexed_as_unavailable()
    {
        using var harness = new ScanTestHarness();
        var root = Path.Combine(harness.Root, "qpn-watch");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "~$261130004.pptx"), "office owner file");
        File.WriteAllText(Path.Combine(root, "261121002.pptx.partial"), "download in progress");
        File.WriteAllText(Path.Combine(root, "261130004.pptx"), "real document");

        var lockedPath = Path.Combine(root, "261121001.xlsx");
        File.WriteAllText(lockedPath, "open in Excel");
        var exclusive = new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None);

        await harness.WatchFolders.AddAsync(root, "Qpn", recursive: true);
        var service = harness.CreateScanService();

        ScanSummary summary;
        try
        {
            summary = (await service.ScanAllAsync()).Single();
        }
        finally
        {
            exclusive.Dispose();
        }

        Assert.Equal(2, summary.TemporarySkipped);
        Assert.Equal(2, summary.Discovered);
        Assert.Equal(1, summary.Added);
        Assert.Equal(1, summary.Locked);

        var lockedRow = (await harness.RowsUnderRootAsync(root)).Single(r => r.Path == lockedPath);
        Assert.False(lockedRow.IsAvailable);
        Assert.Null(lockedRow.Sha256);

        // Releasing the handle lets the next pass fingerprint and restore the row.
        var afterRelease = (await service.ScanAllAsync()).Single();
        Assert.Equal(1, afterRelease.Updated);

        var restored = (await harness.RowsUnderRootAsync(root)).Single(r => r.Path == lockedPath);
        Assert.True(restored.IsAvailable);
        Assert.Equal(lockedRow.Id, restored.Id);
        Assert.Equal(64, restored.Sha256!.Length);
    }

    [Fact]
    public async Task Rename_between_two_service_scans_keeps_the_same_row()
    {
        using var harness = new ScanTestHarness();
        var root = Path.Combine(harness.Root, "qpn-rename");
        Directory.CreateDirectory(root);
        var original = Path.Combine(root, "261130004.pptx");
        File.WriteAllText(original, "same bytes");

        await harness.WatchFolders.AddAsync(root, "Qpn", recursive: true);
        var service = harness.CreateScanService();
        await service.ScanAllAsync();
        var before = Assert.Single(await harness.RowsUnderRootAsync(root));

        var renamed = Path.Combine(root, "261130004_v2.pptx");
        File.Move(original, renamed);
        var summary = (await service.ScanAllAsync()).Single();

        Assert.Equal(1, summary.Renamed);
        Assert.Equal(0, summary.Added);
        Assert.Equal(0, summary.MarkedUnavailable);

        var after = Assert.Single(await harness.RowsUnderRootAsync(root));
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(renamed, after.Path);
        Assert.Equal(before.Sha256, after.Sha256);
    }
}
