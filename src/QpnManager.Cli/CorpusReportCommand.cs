using QpnManager.Application.Matching;
using QpnManager.Infrastructure.Files;

namespace QpnManager.Cli;

/// <summary>
/// <c>corpus [folder]</c>: reviews real file names to gather evidence for the open matching
/// conventions (D-004/D-005/D-007). Names only — no document is opened, copied or uploaded.
/// </summary>
internal static class CorpusReportCommand
{
    private static readonly HashSet<string> NonDocumentExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".json", ".log", ".gitkeep", ".ini" };

    public static int Run(string folder)
    {
        var root = Path.GetFullPath(folder);

        Console.WriteLine("Corpus review — file NAMES only; no document is opened, copied or uploaded");
        Console.WriteLine($"   folder            : {root}");

        if (!Directory.Exists(root))
        {
            Console.WriteLine("   RESULT            : folder not found. Put 20–50 real documents there and run again.");
            return 2;
        }

        var enumOptions = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false,
        };
        var all = Directory.EnumerateFiles(root, "*", enumOptions).ToList();
        var sources = all
            .Where(p => !OfficeTempFileFilter.IsTemporary(p))
            .Where(p => !NonDocumentExtensions.Contains(Path.GetExtension(p)))
            .ToList();

        if (sources.Count == 0)
        {
            Console.WriteLine($"   files             : 0 document(s) in {all.Count} file(s)");
            Console.WriteLine("   RESULT            : nothing to review yet. The folder may be empty or contain only notes.");
            return 2;
        }

        var report = new CorpusNameAnalyzer().Analyze(sources);

        Console.WriteLine($"   files             : {report.FileCount} document(s)"
            + (all.Count > sources.Count ? $", {all.Count - sources.Count} note/temp file(s) ignored" : string.Empty));
        Console.WriteLine($"   with identifier   : {report.FilesWithIdentifier}    without: {report.FilesWithoutIdentifier.Count}");

        Console.WriteLine($"   digit lengths     : {FormatHistogram(report.DigitLengths)}");
        Console.WriteLine($"   accepted suffixes : {FormatTokens(report.AcceptedSuffixes)}");
        Console.WriteLine($"   labels after code : {FormatTokens(report.Labels)}");
        Console.WriteLine($"   suffix separators : {FormatHistogram(report.SuffixSeparators)}");

        Console.WriteLine($"   glued to letters  : {report.GluedFiles.Count}"
            + (report.GluedFiles.Count > 0
                ? $"  e.g. {report.GluedFiles[0]}  (currently NOT matched)"
                : string.Empty));

        Console.WriteLine($"   several codes/file: {report.MultiIdentifierFiles.Count}"
            + Sample(report.MultiIdentifierFiles));

        Console.WriteLine($"   number in >1 file : {report.SharedNumbers.Count}"
            + (report.SharedNumbers.Count > 0
                ? $"  e.g. {report.SharedNumbers[0].NumericPart} -> {{{string.Join(", ", report.SharedNumbers[0].Suffixes)}}} ({report.SharedNumbers[0].FileCount} files)"
                : string.Empty));

        Console.WriteLine($"   no identifier     : {report.FilesWithoutIdentifier.Count}{Sample(report.FilesWithoutIdentifier)}");

        Console.WriteLine();
        Console.WriteLine("   --- evidence for the open decisions (nothing is changed automatically) ---");
        Console.WriteLine($"   D-004 digit length: observed {report.MinObservedDigits}..{report.MaxObservedDigits} over {report.IdentifierCount} identifier(s); "
            + $"configured {report.ConfiguredMinDigits}..{report.ConfiguredMaxDigits}; out-of-range runs: {report.OutOfRangeRuns}");
        Console.WriteLine($"   D-005 vocabulary  : {report.AcceptedSuffixes.Count} accepted token(s); "
            + $"{report.Labels.Count} label token(s) not in the vocabulary: {FormatTokenNames(report.Labels)}");
        Console.WriteLine($"   D-007 spacing     : {report.SpacedSuffixNames} of {report.SuffixedNames} suffixed name(s) put spaces around '-'");

        Console.WriteLine();
        Console.WriteLine("   Note: a label (対策書, Review, Final…) is currently an annotation, not part of identity.");
        Console.WriteLine("   Decide with these numbers which labels are identity suffixes, then update docs/MATCHING_RULES.md.");

        return 0;
    }

    private static string FormatHistogram(IReadOnlyDictionary<int, int> histogram)
        => histogram.Count == 0
            ? "(none)"
            : string.Join("  ", histogram.Select(kv => $"{kv.Key}->{kv.Value}"));

    private static string FormatHistogram(IReadOnlyDictionary<string, int> histogram)
        => histogram.Count == 0
            ? "(none)"
            : string.Join("  ", histogram.Select(kv => $"\"{kv.Key}\"->{kv.Value}"));

    private static string FormatTokens(IReadOnlyList<TokenCount> tokens)
        => tokens.Count == 0
            ? "(none)"
            : string.Join("  ", tokens.Take(8).Select(t => $"{t.Token}->{t.Count}"));

    private static string FormatTokenNames(IReadOnlyList<TokenCount> tokens)
        => tokens.Count == 0 ? "(none)" : string.Join(", ", tokens.Take(8).Select(t => t.Token));

    private static string Sample(IReadOnlyList<string> names)
        => names.Count == 0 ? string.Empty : $"  e.g. {string.Join(", ", names.Take(3))}";
}
