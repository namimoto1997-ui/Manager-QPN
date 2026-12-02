using QpnManager.Domain.Matching;
using QpnManager.Domain.Qpn;

namespace QpnManager.Application.Matching;

/// <summary>One QPN identifier found in a file name, with the text that joined the suffix.</summary>
public sealed record CorpusIdentifierObservation(string Code, string NumericPart, string? Suffix, string Separator);

/// <summary>Text after the numeric part that is not part of the identity (an annotation).</summary>
public sealed record CorpusLabelObservation(string Token, string Separator);

public sealed record CorpusFileObservation(
    string FileName,
    IReadOnlyList<CorpusIdentifierObservation> Identifiers,
    IReadOnlyList<CorpusLabelObservation> Labels,
    IReadOnlyList<string> GluedTokens,
    IReadOnlyList<int> StandaloneDigitRuns)
{
    public bool HasIdentifier => Identifiers.Count > 0;
}

public sealed record TokenCount(string Token, int Count, string SampleFile);

public sealed record NumberGroup(string NumericPart, int FileCount, IReadOnlyList<string> Suffixes);

/// <summary>
/// Evidence for the open matching questions (D-004 length, D-005 vocabulary, D-007 spacing), computed
/// from real file names. It describes the corpus; it does not decide the rules.
/// </summary>
public sealed class CorpusReport
{
    public CorpusReport(IReadOnlyList<CorpusFileObservation> files, int configuredMinDigits, int configuredMaxDigits)
    {
        Files = files;
        ConfiguredMinDigits = configuredMinDigits;
        ConfiguredMaxDigits = configuredMaxDigits;

        var lengths = new SortedDictionary<int, int>();
        foreach (var length in files.SelectMany(f => f.StandaloneDigitRuns))
        {
            lengths[length] = lengths.TryGetValue(length, out var count) ? count + 1 : 1;
        }

        DigitLengths = lengths;

        var identifiers = files.SelectMany(f => f.Identifiers.Select(i => (File: f.FileName, Id: i))).ToList();

        AcceptedSuffixes = identifiers
            .Where(x => x.Id.Suffix is not null)
            .GroupBy(x => x.Id.Suffix!, StringComparer.Ordinal)
            .Select(g => new TokenCount(g.Key, g.Count(), g.Select(x => x.File).OrderBy(n => n, StringComparer.Ordinal).First()))
            .OrderByDescending(t => t.Count)
            .ThenBy(t => t.Token, StringComparer.Ordinal)
            .ToList();

        Labels = files
            .SelectMany(f => f.Labels.Select(l => (File: f.FileName, Label: l)))
            .GroupBy(x => x.Label.Token, StringComparer.Ordinal)
            .Select(g => new TokenCount(g.Key, g.Count(), g.Select(x => x.File).OrderBy(n => n, StringComparer.Ordinal).First()))
            .OrderByDescending(t => t.Count)
            .ThenBy(t => t.Token, StringComparer.Ordinal)
            .ToList();

        var separators = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var separator in identifiers.Where(x => x.Id.Suffix is not null).Select(x => x.Id.Separator))
        {
            separators[separator] = separators.TryGetValue(separator, out var count) ? count + 1 : 1;
        }

        SuffixSeparators = separators;

        GluedFiles = files
            .Where(f => f.GluedTokens.Count > 0)
            .Select(f => $"{f.FileName} -> {f.GluedTokens[0]}")
            .ToList();

        MultiIdentifierFiles = files.Where(f => f.Identifiers.Count > 1).Select(f => f.FileName).ToList();

        FilesWithoutIdentifier = files.Where(f => !f.HasIdentifier).Select(f => f.FileName).ToList();

        SharedNumbers = identifiers
            .GroupBy(x => x.Id.NumericPart, StringComparer.Ordinal)
            .Select(g => new
            {
                NumericPart = g.Key,
                Files = g.Select(x => x.File).Distinct(StringComparer.Ordinal).Count(),
                Suffixes = g.Select(x => x.Id.Suffix ?? "(none)").Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToList(),
            })
            .Where(g => g.Files > 1)
            .Select(g => new NumberGroup(g.NumericPart, g.Files, g.Suffixes))
            .OrderByDescending(g => g.FileCount)
            .ThenBy(g => g.NumericPart, StringComparer.Ordinal)
            .ToList();

        var qpnLengths = identifiers.Select(x => x.Id.NumericPart.Length).ToList();
        MinObservedDigits = qpnLengths.Count == 0 ? configuredMinDigits : qpnLengths.Min();
        MaxObservedDigits = qpnLengths.Count == 0 ? configuredMaxDigits : qpnLengths.Max();
        IdentifierCount = identifiers.Count;
        OutOfRangeRuns = files.SelectMany(f => f.StandaloneDigitRuns).Count(l => l is >= 5 and <= 20 && (l < configuredMinDigits || l > configuredMaxDigits));
    }

    public IReadOnlyList<CorpusFileObservation> Files { get; }

    public int ConfiguredMinDigits { get; }

    public int ConfiguredMaxDigits { get; }

    public int FileCount => Files.Count;

    public int IdentifierCount { get; }

    public int FilesWithIdentifier => Files.Count(f => f.HasIdentifier);

    public IReadOnlyList<string> FilesWithoutIdentifier { get; }

    /// <summary>Standalone digit-run length → number of occurrences (4..20 digits).</summary>
    public IReadOnlyDictionary<int, int> DigitLengths { get; }

    public IReadOnlyList<TokenCount> AcceptedSuffixes { get; }

    public IReadOnlyList<TokenCount> Labels { get; }

    /// <summary>The exact text between number and suffix: <c>-</c>, <c> - </c>, …</summary>
    public IReadOnlyDictionary<string, int> SuffixSeparators { get; }

    public IReadOnlyList<string> GluedFiles { get; }

    public IReadOnlyList<string> MultiIdentifierFiles { get; }

    public IReadOnlyList<NumberGroup> SharedNumbers { get; }

    public int MinObservedDigits { get; }

    public int MaxObservedDigits { get; }

    public int OutOfRangeRuns { get; }

    public int SuffixedNames => AcceptedSuffixes.Sum(s => s.Count);

    /// <summary>Suffixed names whose separator contains whitespace, e.g. <c>261130004 - VOC</c> (D-007).</summary>
    public int SpacedSuffixNames => SuffixSeparators.Where(kv => kv.Key.Any(char.IsWhiteSpace)).Sum(kv => kv.Value);
}

/// <summary>
/// Read-only review of a folder of real documents: it looks at names only and never opens content.
/// Use it before changing the identifier rules so the change is based on evidence, not assumption.
/// </summary>
public sealed class CorpusNameAnalyzer
{
    private readonly FilenameIdentifierScanner _scanner;
    private readonly QpnCodeConventions _conventions;

    public CorpusNameAnalyzer(QpnCodeConventions? conventions = null)
    {
        _conventions = conventions ?? QpnCodeConventions.Default;
        _scanner = new FilenameIdentifierScanner(_conventions);
    }

    public CorpusReport Analyze(IEnumerable<string> pathsOrNames)
    {
        ArgumentNullException.ThrowIfNull(pathsOrNames);

        var files = new List<CorpusFileObservation>();
        foreach (var raw in pathsOrNames)
        {
            var fileName = FilenameIdentifierScanner.LeafName(raw);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                continue;
            }

            files.Add(AnalyzeFile(fileName));
        }

        return new CorpusReport(files, QpnIdentifier.MinDigits, QpnIdentifier.MaxDigits);
    }

    public CorpusFileObservation AnalyzeFile(string fileName)
    {
        var normalized = TextNormalizer.Normalize(FilenameIdentifierScanner.LeafName(fileName));
        var scanned = _scanner.Scan(normalized);

        var identifiers = new List<CorpusIdentifierObservation>(scanned.Count);
        var labels = new List<CorpusLabelObservation>();

        foreach (var found in scanned)
        {
            var numericEnd = found.Offset + found.Identifier.NumericPart.Length;
            var (separator, token) = ReadLabel(normalized, numericEnd);

            identifiers.Add(new CorpusIdentifierObservation(
                found.Identifier.Code,
                found.Identifier.NumericPart,
                found.Identifier.Suffix,
                separator));

            if (token.Length > 0 && !string.Equals(token, found.Identifier.Suffix, StringComparison.OrdinalIgnoreCase))
            {
                labels.Add(new CorpusLabelObservation(token, separator));
            }
        }

        return new CorpusFileObservation(
            fileName,
            identifiers,
            labels,
            FindGluedTokens(normalized),
            StandaloneDigitRuns(normalized));
    }

    /// <summary>Reads the separator and the following letter token, e.g. <c>" - "</c> + <c>"VOC"</c>.</summary>
    private static (string Separator, string Token) ReadLabel(string name, int numericEnd)
    {
        var i = numericEnd;
        if (i >= name.Length)
        {
            return (string.Empty, string.Empty);
        }

        // A letter or digit glued to the number is not a separator-led label.
        if (!char.IsWhiteSpace(name[i]) && name[i] != '-' && name[i] != '_')
        {
            return (string.Empty, string.Empty);
        }

        var start = i;
        while (i < name.Length && char.IsWhiteSpace(name[i]))
        {
            i++;
        }

        if (i >= name.Length || (name[i] != '-' && name[i] != '_'))
        {
            return (string.Empty, string.Empty);
        }

        i++;
        while (i < name.Length && char.IsWhiteSpace(name[i]))
        {
            i++;
        }

        var tokenStart = i;
        while (i < name.Length && char.IsLetter(name[i]) && i - tokenStart < 16)
        {
            i++;
        }

        var token = name[tokenStart..i];
        return token.Length == 0 ? (string.Empty, string.Empty) : (name[start..tokenStart], token);
    }

    /// <summary>Digit runs that the scanner silently skips because a letter follows them.</summary>
    private static List<string> FindGluedTokens(string name)
    {
        var glued = new List<string>();
        var i = 0;
        while (i < name.Length)
        {
            if (!char.IsAsciiDigit(name[i]))
            {
                i++;
                continue;
            }

            var start = i;
            while (i < name.Length && char.IsAsciiDigit(name[i]))
            {
                i++;
            }

            var length = i - start;
            if (length < QpnIdentifier.MinDigits || length > QpnIdentifier.MaxDigits || i >= name.Length || !char.IsLetter(name[i]))
            {
                continue;
            }

            var end = i;
            while (end < name.Length && char.IsLetter(name[end]) && end - i < 4)
            {
                end++;
            }

            glued.Add(name[start..end]);
        }

        return glued;
    }

    /// <summary>Digit-run lengths the scanner itself would consider (right-glued runs excluded).</summary>
    private static List<int> StandaloneDigitRuns(string name)
    {
        var lengths = new List<int>();
        var i = 0;
        while (i < name.Length)
        {
            if (!char.IsAsciiDigit(name[i]))
            {
                i++;
                continue;
            }

            var start = i;
            while (i < name.Length && char.IsAsciiDigit(name[i]))
            {
                i++;
            }

            var length = i - start;
            var gluedRight = i < name.Length && char.IsLetter(name[i]);
            if (!gluedRight && length is >= 4 and <= 20)
            {
                lengths.Add(length);
            }
        }

        return lengths;
    }
}
