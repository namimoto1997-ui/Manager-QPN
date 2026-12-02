using System.Diagnostics.CodeAnalysis;

namespace QpnManager.Domain.Qpn;

/// <summary>
/// A normalized QPN identifier such as <c>261130004</c> or <c>261130004-VOC</c>.
/// </summary>
/// <remarks>
/// Identity rules (see docs/MATCHING_RULES.md):
/// <list type="bullet">
/// <item>Identity is the full canonical code: numeric part plus optional <c>-SUFFIX</c>.</item>
/// <item>The suffix is part of identity: <c>261130004-VOC</c> is a different QPN from <c>261130004</c>.</item>
/// <item>The suffix is case-insensitive and canonicalized to upper invariant.</item>
/// <item>Numeric part length is validated but never truncated, so similar numbers can never collapse into one.</item>
/// </list>
/// </remarks>
public sealed record QpnIdentifier
{
    public const int MinDigits = 6;
    public const int MaxDigits = 14;
    public const int MaxSuffixLength = 12;

    private QpnIdentifier(string numericPart, string? suffix)
    {
        NumericPart = numericPart;
        Suffix = suffix;
        Code = suffix is null ? numericPart : numericPart + "-" + suffix;
    }

    /// <summary>Digits only, exactly as they appear in the code (no padding, no truncation).</summary>
    public string NumericPart { get; }

    /// <summary>Optional upper-case suffix, for example <c>VOC</c>.</summary>
    public string? Suffix { get; }

    /// <summary>Canonical identity, for example <c>261130004-VOC</c>.</summary>
    public string Code { get; }

    public bool HasSuffix => Suffix is not null;

    /// <summary>Parses user input or a bare code token. Returns false instead of guessing.</summary>
    public static bool TryParse(string? raw, [NotNullWhen(true)] out QpnIdentifier? identifier)
    {
        identifier = null;
        var text = TextNormalizer.Normalize(raw);
        if (text.Length == 0)
        {
            return false;
        }

        var dash = text.IndexOf('-');
        string numeric;
        string? suffix = null;

        if (dash < 0)
        {
            numeric = text;
        }
        else
        {
            numeric = text[..dash].Trim();
            var tail = text[(dash + 1)..].Trim();
            if (!IsValidSuffix(tail))
            {
                return false;
            }

            suffix = tail.ToUpperInvariant();
        }

        if (!IsValidNumericPart(numeric))
        {
            return false;
        }

        identifier = new QpnIdentifier(numeric, suffix);
        return true;
    }

    /// <summary>Parses and throws when the value is not a valid QPN identifier.</summary>
    public static QpnIdentifier Parse(string raw)
        => TryParse(raw, out var identifier)
            ? identifier
            : throw new FormatException($"'{raw}' is not a valid QPN identifier.");

    /// <summary>Creates an identifier from already-separated parts (used by the filename scanner).</summary>
    public static QpnIdentifier Create(string numericPart, string? suffix)
    {
        var normalizedNumeric = TextNormalizer.Normalize(numericPart);
        if (!IsValidNumericPart(normalizedNumeric))
        {
            throw new ArgumentException($"'{numericPart}' is not a valid QPN numeric part.", nameof(numericPart));
        }

        var normalizedSuffix = string.IsNullOrWhiteSpace(suffix) ? null : TextNormalizer.Normalize(suffix).ToUpperInvariant();
        if (normalizedSuffix is not null && !IsValidSuffix(normalizedSuffix))
        {
            throw new ArgumentException($"'{suffix}' is not a valid QPN suffix.", nameof(suffix));
        }

        return new QpnIdentifier(normalizedNumeric, normalizedSuffix);
    }

    public static bool IsValidNumericPart(string? numeric)
    {
        if (string.IsNullOrEmpty(numeric) || numeric!.Length < MinDigits || numeric.Length > MaxDigits)
        {
            return false;
        }

        foreach (var ch in numeric)
        {
            if (!char.IsAsciiDigit(ch))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsValidSuffix(string? suffix)
    {
        if (string.IsNullOrEmpty(suffix) || suffix!.Length > MaxSuffixLength)
        {
            return false;
        }

        foreach (var ch in suffix)
        {
            if (!char.IsLetter(ch))
            {
                return false;
            }
        }

        return true;
    }

    public override string ToString() => Code;
}
