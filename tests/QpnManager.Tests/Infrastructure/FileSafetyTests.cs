using System.Text;
using QpnManager.Infrastructure.Files;
using Xunit;

namespace QpnManager.Tests.Infrastructure;

public sealed class FileSafetyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qpn-desk-files", Guid.NewGuid().ToString("N"));

    public FileSafetyTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Theory]
    [InlineData("~$261130004-VOC.pptx", true)]
    [InlineData(".~lock.261130004.pptx#", true)]
    [InlineData("261130004.pptx.partial", true)]
    [InlineData("261130004.xlsx.crdownload", true)]
    [InlineData("report.tmp", true)]
    [InlineData("261130004-VOC.pptx", false)]
    [InlineData("261130004.xlsx", false)]
    public void Temporary_office_and_download_files_are_filtered(string name, bool expected)
        => Assert.Equal(expected, OfficeTempFileFilter.IsTemporary(name));

    [Fact]
    public async Task Fingerprint_is_stable_and_does_not_modify_the_source()
    {
        var path = Path.Combine(_root, "261130004-VOC.pptx");
        var payload = Encoding.UTF8.GetBytes("synthetic office payload");
        await File.WriteAllBytesAsync(path, payload);
        var before = new FileInfo(path);
        var lengthBefore = before.Length;
        var writeBefore = before.LastWriteTimeUtc;

        var hash1 = await FileFingerprint.ComputeSha256Async(path);
        var hash2 = await FileFingerprint.ComputeSha256Async(path);

        Assert.Equal(hash1, hash2);
        Assert.Equal(64, hash1.Length);

        var after = new FileInfo(path);
        Assert.Equal(lengthBefore, after.Length);
        Assert.Equal(writeBefore, after.LastWriteTimeUtc);
        Assert.Equal(payload, await File.ReadAllBytesAsync(path));
    }

    [Fact]
    public async Task Fingerprint_changes_when_content_changes()
    {
        var path = Path.Combine(_root, "261121001.xlsx");
        await File.WriteAllTextAsync(path, "v1");
        var first = await FileFingerprint.ComputeSha256Async(path);
        await File.WriteAllTextAsync(path, "v2");
        var second = await FileFingerprint.ComputeSha256Async(path);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Missing_file_is_reported_without_throwing()
        => Assert.Equal(FileAvailabilityKind.Missing, FileAvailabilityProbe.Probe(Path.Combine(_root, "nope.pptx")).Kind);

    [Fact]
    public async Task Readable_file_is_available_and_size_is_reported()
    {
        var path = Path.Combine(_root, "261130004.pptx");
        await File.WriteAllTextAsync(path, "hello");
        var availability = FileAvailabilityProbe.Probe(path);
        Assert.True(availability.IsAvailable);
        Assert.Equal(5, availability.SizeBytes);
    }
}
