using QpnManager.Domain.Matching;

namespace QpnManager.Infrastructure.Files;

/// <summary>
/// Filters Office lock files and partially written downloads so they never enter the file index
/// (mandatory matching scenario: temporary Office file, partially copied file).
/// </summary>
public static class OfficeTempFileFilter
{
    private static readonly string[] TransientSuffixes =
    [
        ".tmp", ".partial", ".crdownload", ".download", ".part", ".lock", ".laccdb",
    ];

    public static bool IsTemporary(string? pathOrFileName)
    {
        var name = FilenameIdentifierScanner.LeafName(pathOrFileName).Trim();
        if (name.Length == 0)
        {
            return true;
        }

        // Word/Excel/PowerPoint owner files: "~$Report.pptx".
        if (name.StartsWith("~$", StringComparison.Ordinal))
        {
            return true;
        }

        // Word autosave files.
        if (name.StartsWith(".~", StringComparison.Ordinal))
        {
            return true;
        }

        foreach (var suffix in TransientSuffixes)
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

}
