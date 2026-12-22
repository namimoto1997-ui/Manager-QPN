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
    private const int MaxValuesPerImport = 2_000_000;
    private static int _codePagesRegistered;

    public ExcelCodeSourceReader()
    {
        // .xls (BIFF) decoding on non-Windows hosts requires the code pages provider.
        if (Interlocked.Exchange(ref _codePagesRegistered, 1) == 0)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }
    }

    public Task<IReadOnlyList<SheetPreview>> ListSheetsAsync(
        Stream source,
        int previewRowCount = 5,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("The source stream is not readable.", nameof(source));
        }

        if (previewRowCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(previewRowCount), previewRowCount, "Preview row count must not be negative.");
        }

        var previews = new List<SheetPreview>();
        using var reader = ExcelReaderFactory.CreateReader(
            source,
            new ExcelReaderConfiguration { LeaveOpen = true });

        do
        {
            ct.ThrowIfCancellationRequested();
            var previewRows = new List<IReadOnlyList<string?>>();
            var totalRows = 0;
            var columnCount = reader.FieldCount;

            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                totalRows++;
                var rowColumns = reader.FieldCount;
                if (rowColumns > columnCount)
                {
                    columnCount = rowColumns;
                }

                if (previewRows.Count < previewRowCount)
                {
                    var values = new string?[rowColumns];
                    for (var index = 0; index < rowColumns; index++)
                    {
                        values[index] = Format(reader.IsDBNull(index) ? null : reader.GetValue(index));
                    }

                    previewRows.Add(values);
                }
            }

            // Normalize preview row widths if a later row had more columns than an earlier preview row.
            for (var r = 0; r < previewRows.Count; r++)
            {
                if (previewRows[r].Count < columnCount)
                {
                    var padded = new string?[columnCount];
                    for (var c = 0; c < previewRows[r].Count; c++)
                    {
                        padded[c] = previewRows[r][c];
                    }

                    previewRows[r] = padded;
                }
            }

            previews.Add(new SheetPreview(reader.Name, totalRows, columnCount, previewRows));
        }
        while (reader.NextResult());

        return Task.FromResult<IReadOnlyList<SheetPreview>>(previews);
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
        var column = options.ResolveColumnIndex();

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

            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                var rowFirst = column is { } selected ? selected : 0;
                var rowLast = column is { } selectedLast ? selectedLast : reader.FieldCount - 1;
                for (var index = rowFirst; index <= rowLast && index < reader.FieldCount; index++)
                {
                    if (!reader.IsDBNull(index) && Format(reader.GetValue(index)) is { } text)
                    {
                        if (values.Count >= MaxValuesPerImport)
                        {
                            throw new InvalidOperationException(
                                $"Excel source exceeds the safety limit of {MaxValuesPerImport:N0} non-empty cells.");
                        }

                        values.Add(text);
                    }
                }
            }
        }
        while (reader.NextResult());

        return Task.FromResult<IReadOnlyList<string>>(values);
    }

    private static string? Format(object? value)
    {
        var text = value switch
        {
            null => null,
            double number => FormatDouble(number),
            DateTime date => date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static string? FormatDouble(double number)
    {
        if (!double.IsFinite(number))
        {
            return null;
        }

        if (Math.Truncate(number) == number && number is >= -9_007_199_254_740_992d and <= 9_007_199_254_740_992d)
        {
            return ((long)number).ToString(CultureInfo.InvariantCulture);
        }

        return number.ToString("G17", CultureInfo.InvariantCulture);
    }
}
