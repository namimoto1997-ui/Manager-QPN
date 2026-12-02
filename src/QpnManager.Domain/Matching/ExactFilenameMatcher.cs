using QpnManager.Domain.Qpn;

namespace QpnManager.Domain.Matching;

public enum MatchKind
{
    /// <summary>No identifier-like token relates to the code.</summary>
    None = 0,

    /// <summary>Full identity match (numeric part and suffix both equal).</summary>
    Exact = 1,

    /// <summary>Same numeric part, different suffix. Must never be auto-linked.</summary>
    NearMissSuffix = 2,

    /// <summary>A numerically similar but different identifier. Surfaced as a candidate only.</summary>
    NearMissNumber = 3,
}

/// <summary>Why a file name matched, and which scanned token it matched on. The UI words the reason from <see cref="Kind"/>.</summary>
public sealed record FilenameMatch(MatchKind Kind, QpnIdentifier Code, string FileName, ScannedIdentifier? Candidate)
{
    public bool IsExact => Kind == MatchKind.Exact;
}

/// <summary>
/// Level 1 matching: exact filename matching on full identifier identity.
/// Never uses uncontrolled substring matching, so suffix-less and suffixed codes cannot be confused.
/// </summary>
public sealed class ExactFilenameMatcher
{
    private readonly FilenameIdentifierScanner _scanner;

    public ExactFilenameMatcher(FilenameIdentifierScanner? scanner = null)
        => _scanner = scanner ?? new FilenameIdentifierScanner();

    public IReadOnlyList<ScannedIdentifier> Scan(string? pathOrFileName) => _scanner.Scan(pathOrFileName);

    public FilenameMatch Match(QpnIdentifier code, string? pathOrFileName)
    {
        ArgumentNullException.ThrowIfNull(code);

        var fileName = FilenameIdentifierScanner.LeafName(pathOrFileName);
        var scanned = _scanner.Scan(fileName);

        var exact = scanned.FirstOrDefault(c => string.Equals(c.Identifier.Code, code.Code, StringComparison.Ordinal));
        if (exact is not null)
        {
            return new FilenameMatch(MatchKind.Exact, code, fileName, exact);
        }

        // Same numeric part but a different suffix: the suffix is part of identity, so never auto-link.
        var sameNumber = scanned.FirstOrDefault(c => string.Equals(c.Identifier.NumericPart, code.NumericPart, StringComparison.Ordinal));
        if (sameNumber is not null)
        {
            return new FilenameMatch(MatchKind.NearMissSuffix, code, fileName, sameNumber);
        }

        var similar = scanned.FirstOrDefault(c =>
            c.Identifier.NumericPart.Contains(code.NumericPart, StringComparison.Ordinal) ||
            code.NumericPart.Contains(c.Identifier.NumericPart, StringComparison.Ordinal));

        return similar is null
            ? new FilenameMatch(MatchKind.None, code, fileName, null)
            : new FilenameMatch(MatchKind.NearMissNumber, code, fileName, similar);
    }
}
