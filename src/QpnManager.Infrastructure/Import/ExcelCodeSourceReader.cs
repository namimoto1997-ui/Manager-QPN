using System.Globalization;
using System.Text;
using ExcelDataReader;
using QpnManager.Application.Import;

namespace QpnManager.Infrastructure.Import;

/// <summary>
/// Reads code lists from .xlsx/.xls files, read-only and with optional sheet/column selection.
/// The caller owns the stream; it is never modified or closed by this reader.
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

    public Task<IReadOnlyList<string>> ReadCodesAsync(
        Stream source,
        CodeSourceOptions? options = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("The source stream is not readable.", nameof(source));
        }

        options ??= new CodeSourceOptions();
        var columnIndex = options.ResolveColumnIndex();
        if (columnIndex is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Column index must not be negative.");
        }

        var values = new List<string>();
        using var reader = ExcelReaderFactory.CreateReader(
            source,
            new ExcelReaderConfiguration { LeaveOpen = true });

        do
        {
            ct.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(options.SheetName) &&
                !string.Equals(reader.Name, options.SheetName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var first = columnIndex ?? 0;
            var last = columnIndex ?? reader.FieldCount - 1;

            while (reader.Read())
            {
                for (var column = first; column <= last && column < reader.FieldCount; column++)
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
