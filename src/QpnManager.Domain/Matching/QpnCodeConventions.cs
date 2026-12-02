namespace QpnManager.Domain.Matching;

/// <summary>
/// Configurable code conventions. Only suffixes in this vocabulary are treated as part of a
/// filename identifier; other trailing words ("-Review", "-Final") are ignored so that a plain
/// code still matches its annotated filename. Confirmed by clarifications in docs/MATCHING_RULES.md.
/// </summary>
public sealed class QpnCodeConventions
{
    public static QpnCodeConventions Default { get; } = new(["VOC"]);

    public QpnCodeConventions(IEnumerable<string> knownSuffixes)
    {
        ArgumentNullException.ThrowIfNull(knownSuffixes);
        KnownSuffixes = knownSuffixes
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToUpperInvariant())
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Upper-invariant suffix vocabulary, e.g. <c>VOC</c>.</summary>
    public IReadOnlySet<string> KnownSuffixes { get; }

    public bool IsKnownSuffix(string suffix) => !string.IsNullOrEmpty(suffix) && KnownSuffixes.Contains(suffix.ToUpperInvariant());

    public QpnCodeConventions With(params string[] extraSuffixes) => new(KnownSuffixes.Concat(extraSuffixes ?? []));
}
