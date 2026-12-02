using System.Text;

namespace QpnManager.Domain.Qpn;

/// <summary>
/// Unicode-stable text helpers shared by identifier parsing and filename scanning.
/// Filenames arrive in NFC or NFD form depending on how they were created or copied;
/// all comparisons in the domain happen on normalized text.
/// </summary>
public static class TextNormalizer
{
    /// <summary>Normalizes to Unicode NFC, maps full-width digits and dashes, strips control characters.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var form = value!.Normalize(NormalizationForm.FormC);
        var builder = new StringBuilder(form.Length);
        foreach (var ch in form)
        {
            switch (ch)
            {
                case '\u00A0' or '\u2007' or '\u202F':
                    builder.Append(' ');
                    break;
                case '\uFF0D' or '\u2010' or '\u2011' or '\u2013' or '\u2014':
                    builder.Append('-');
                    break;
                default:
                    if (ch >= '\uFF10' && ch <= '\uFF19')
                    {
                        builder.Append((char)('0' + (ch - '\uFF10')));
                    }
                    else if (char.IsControl(ch))
                    {
                        builder.Append(' ');
                    }
                    else
                    {
                        builder.Append(ch);
                    }

                    break;
            }
        }

        return builder.ToString().Trim();
    }
}
