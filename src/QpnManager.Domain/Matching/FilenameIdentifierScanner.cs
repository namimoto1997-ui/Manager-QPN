using QpnManager.Domain.Qpn;

namespace QpnManager.Domain.Matching;

/// <summary>One identifier found inside a file name, with its position for traceability in the UI.</summary>
public sealed record ScannedIdentifier(QpnIdentifier Identifier, int Offset, int Length, string RawToken);

/// <summary>
/// Extracts QPN identifiers from file names without substring matching.
/// A candidate is a maximal ASCII digit run of <see cref="QpnIdentifier.MinDigits"/>..<see cref="QpnIdentifier.MaxDigits"/> digits,
/// optionally followed by a separator and a known suffix (for example <c>-VOC</c>).
/// </summary>
public sealed class FilenameIdentifierScanner
{
    private readonly QpnCodeConventions _conventions;

    public FilenameIdentifierScanner(QpnCodeConventions? conventions = null)
        => _conventions = conventions ?? QpnCodeConventions.Default;

    /// <summary>Returns the file name portion of a Windows or POSIX path (works on any host OS).</summary>
    public static string LeafName(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.Empty;
        }

        var value = path!;
        var cut = value.LastIndexOfAny(['/', '\\']);
        return cut >= 0 ? value[(cut + 1)..] : value;
    }

    public IReadOnlyList<ScannedIdentifier> Scan(string? pathOrFileName)
    {
        var name = TextNormalizer.Normalize(LeafName(pathOrFileName));
        var found = new List<ScannedIdentifier>();
        var index = 0;

        while (index < name.Length)
        {
            if (!char.IsAsciiDigit(name[index]))
            {
                index++;
                continue;
            }

            var start = index;
            while (index < name.Length && char.IsAsciiDigit(name[index]))
            {
                index++;
            }

            var digitCount = index - start;
            if (digitCount < QpnIdentifier.MinDigits || digitCount > QpnIdentifier.MaxDigits)
            {
                continue;
            }

            // Digits glued directly to letters ("261130004A") are a different token, not a QPN code.
            if (index < name.Length && char.IsLetter(name[index]))
            {
                continue;
            }

            var numeric = name.Substring(start, digitCount);
            var end = index;
            string? suffix = null;
            if (TryReadKnownSuffix(name, index, out var suffixText, out var suffixEnd))
            {
                suffix = suffixText;
                end = suffixEnd;
            }

            var identifier = QpnIdentifier.Create(numeric, suffix);
            found.Add(new ScannedIdentifier(identifier, start, end - start, name.Substring(start, end - start)));
            index = Math.Max(end, index);
        }

        return found;
    }

    private bool TryReadKnownSuffix(string name, int index, out string suffix, out int end)
    {
        suffix = string.Empty;
        end = index;

        var probe = index;
        while (probe < name.Length && char.IsWhiteSpace(name[probe]))
        {
            probe++;
        }

        if (probe >= name.Length || name[probe] != '-')
        {
            return false;
        }

        probe++;
        while (probe < name.Length && char.IsWhiteSpace(name[probe]))
        {
            probe++;
        }

        var lettersStart = probe;
        while (probe < name.Length && char.IsLetter(name[probe]))
        {
            probe++;
        }

        if (probe == lettersStart)
        {
            return false;
        }

        var text = name[lettersStart..probe];
        if (text.Length > QpnIdentifier.MaxSuffixLength)
        {
            return false;
        }

        // A letter or digit immediately after the suffix means this is not a suffix token ("-V2").
        if (probe < name.Length && char.IsLetterOrDigit(name[probe]))
        {
            return false;
        }

        if (!_conventions.IsKnownSuffix(text))
        {
            return false;
        }

        suffix = text.ToUpperInvariant();
        end = probe;
        return true;
    }
}
