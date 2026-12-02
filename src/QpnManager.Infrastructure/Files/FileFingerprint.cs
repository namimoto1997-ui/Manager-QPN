using System.Security.Cryptography;

namespace QpnManager.Infrastructure.Files;

/// <summary>
/// SHA-256 fingerprints for change detection and for proving read-only safety
/// (safety test: source file hash unchanged during read-only operations).
/// Files are opened with <see cref="FileShare.ReadWrite"/> so a document open in Office is never blocked.
/// </summary>
public static class FileFingerprint
{
    public static async Task<string> ComputeSha256Async(string path, CancellationToken ct = default)
    {
        await using var stream = new FileStream(
            path,
            new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.ReadWrite | FileShare.Delete,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                BufferSize = 81920,
            });

        var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexStringLower(hash);
    }
}
