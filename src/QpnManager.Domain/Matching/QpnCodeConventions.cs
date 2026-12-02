namespace QpnManager.Domain.Matching;

/// <summary>
/// Suffix vocabulary. Only suffixes listed here are treated as part of a filename identifier;
/// other trailing words ("-Review", "-Final") are ignored so that a plain code still matches its
/// annotated filename. Confirmed by clarifications in docs/MATCHING_RULES.md.
/// </summary>
public sealed class QpnCodeConventions
{
    public static QpnCodeConventions Default { get; } = new(["VOC"]);

    private readonly HashSet<string> _suffixes;

    public QpnCodeConventions(IEnumerable<string> knownSuffixes)
    {
        ArgumentNullException.ThrowIfNull(knownSuffixes);
        _suffixes = knownSuffixes
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToUpperInvariant())
            .ToHashSet(StringComparer.Ordinal);
    }

    public bool IsKnownSuffix(string suffix) => !string.IsNullOrEmpty(suffix) && _suffixes.Contains(suffix.ToUpperInvariant());
}
