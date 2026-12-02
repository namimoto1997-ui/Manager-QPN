using QpnManager.Domain.Qpn;

namespace QpnManager.Application.Import;

/// <summary>Helpers that turn pasted spreadsheet text into candidate values.</summary>
public static class QpnImportNormalization
{
    private static readonly HashSet<string> HeaderWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "qpn", "qpn code", "qpn_code", "code", "mã", "ma", "mã qpn", "ma qpn", "mã qpn ", "stt", "no", "no.", "序号", "番号", "관리번호",
    };

    /// <summary>
    /// Splits pasted text into candidate values. Handles CRLF/LF, tabs (Excel paste), commas and semicolons.
    /// Empty lines are dropped so line numbers stay meaningful for the remaining rows.
    /// </summary>
    public static IReadOnlyList<string> SplitPastedText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        char[] separators = ['\t', ',', ';'];
        var values = new List<string>();
        foreach (var line in text!.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (line.Trim().Length == 0)
            {
                continue;
            }

            values.AddRange(line.Split(separators));
        }

        return values;
    }

    public static bool IsHeader(string? value)
    {
        var text = TextNormalizer.Normalize(value);
        return text.Length > 0 && HeaderWords.Contains(text);
    }
}
