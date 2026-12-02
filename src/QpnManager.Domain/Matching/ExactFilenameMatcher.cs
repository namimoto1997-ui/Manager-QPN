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

public sealed record FilenameMatch(
    MatchKind Kind,
    QpnIdentifier Code,
    string FileName,
    ScannedIdentifier? Candidate,
    string Reason)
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

        foreach (var candidate in scanned)
        {
            if (string.Equals(candidate.Identifier.Code, code.Code, StringComparison.Ordinal))
            {
                return new FilenameMatch(
                    MatchKind.Exact,
                    code,
                    fileName,
                    candidate,
                    "Full identifier identity match (numeric part + suffix).");
            }
        }

        var sameNumber = scanned.FirstOrDefault(c => string.Equals(c.Identifier.NumericPart, code.NumericPart, StringComparison.Ordinal));
        if (sameNumber is not null)
        {
            return new FilenameMatch(
                MatchKind.NearMissSuffix,
                code,
                fileName,
                sameNumber,
                "Same numeric part but a different suffix; suffix is part of identifier identity.");
        }

        var similar = scanned.FirstOrDefault(c =>
            c.Identifier.NumericPart.Contains(code.NumericPart, StringComparison.Ordinal) ||
            code.NumericPart.Contains(c.Identifier.NumericPart, StringComparison.Ordinal));

        if (similar is not null)
        {
            return new FilenameMatch(
                MatchKind.NearMissNumber,
                code,
                fileName,
                similar,
                "Numerically similar identifier; offered as a manual candidate, never auto-linked.");
        }

        return new FilenameMatch(MatchKind.None, code, fileName, null, "No QPN identifier token in the file name.");
    }

    /// <summary>Matches many files against one code, preserving order, for the matching review screen.</summary>
    public IReadOnlyList<FilenameMatch> MatchMany(QpnIdentifier code, IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return paths.Select(p => Match(code, p)).ToList();
    }
}
