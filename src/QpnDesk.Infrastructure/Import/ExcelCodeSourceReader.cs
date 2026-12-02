using System.Globalization;
using System.Text;
using ExcelDataReader;
using QpnDesk.Application.Import;

namespace QpnDesk.Infrastructure.Import;

/// <summary>
/// Reads code lists from .xlsx/.xls files. Read-only: the source workbook is opened from a stream
/// the caller owns, never modified, and never locked beyond the read.
/// </summary>
public sealed class ExcelCodeSourceReader : ICodeSourceReader
{
    private static int _codePagesRegistered;

    public ExcelCodeSourceReader()
    {
        // .xls (BIFF) decoding on non-Windows hosts requires the code pages provider.
        if (Interlocked.Exchange(ref _codePagesRegistered, 1) == 0)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }
    }

    public Task<IReadOnlyList<string>> ReadCodesAsync(Stream source, string? sheetName = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("The source stream is not readable.", nameof(source));
        }

        var values = new List<string>();
        // LeaveOpen: the caller owns the stream and may read it again (or dispose it).
        using var reader = ExcelReaderFactory.CreateReader(
            source,
            new ExcelReaderConfiguration { LeaveOpen = true });

        do
        {
            ct.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(sheetName) &&
                !string.Equals(reader.Name, sheetName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            while (reader.Read())
            {
                for (var column = 0; column < reader.FieldCount; column++)
                {
                    if (reader.IsDBNull(column))
                    {
                        continue;
                    }

                    var text = reader.GetValue(column) switch
                    {
                        null => null,
                        double number => ((long)number).ToString(CultureInfo.InvariantCulture),
                        DateTime date => date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                        _ => Convert.ToString(reader.GetValue(column), CultureInfo.InvariantCulture),
                    };

                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        values.Add(text.Trim());
                    }
                }
            }
        }
        while (reader.NextResult());

        return Task.FromResult<IReadOnlyList<string>>(values);
    }
}
