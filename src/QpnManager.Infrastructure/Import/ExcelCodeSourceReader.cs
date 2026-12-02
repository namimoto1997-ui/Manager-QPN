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
                if (previewRows.Count < previewRowCount)
                {
                    var values = new string?[columnCount];
                    for (var index = 0; index < columnCount; index++)
                    {
                        values[index] = Format(reader.IsDBNull(index) ? null : reader.GetValue(index));
                    }

                    previewRows.Add(values);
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

            // A selected column is read alone; without a selection every column is read.
            var (first, last) = column is { } selected ? (selected, selected) : (0, reader.FieldCount - 1);

            while (reader.Read())
            {
                for (var index = first; index <= last && index < reader.FieldCount; index++)
                {
                    if (!reader.IsDBNull(index) && Format(reader.GetValue(index)) is { } text)
                    {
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
            double number => ((long)number).ToString(CultureInfo.InvariantCulture),
            DateTime date => date.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
