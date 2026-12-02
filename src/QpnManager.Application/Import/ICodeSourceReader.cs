namespace QpnManager.Application.Import;

/// <summary>
/// Selection for reading a code list from a workbook. Master Plan M01 requires choosing sheet and column,
/// because a real QPN workbook contains more than one column of text.
/// </summary>
public sealed record CodeSourceOptions(string? SheetName = null, int? ColumnIndex = null, string? ColumnLetter = null)
{
    /// <summary>
    /// The zero-based column to read: <see cref="ColumnIndex"/> wins over <see cref="ColumnLetter"/>,
    /// and <c>null</c> means every column. An invalid selection fails here, not in each reader.
    /// </summary>
    public int? ResolveColumnIndex()
    {
        if (ColumnIndex is { } explicitIndex)
        {
            return explicitIndex >= 0
                ? explicitIndex
                : throw new ArgumentOutOfRangeException(nameof(ColumnIndex), explicitIndex, "Column index must not be negative.");
        }

        if (string.IsNullOrWhiteSpace(ColumnLetter))
        {
            return null;
        }

        var index = 0;
        foreach (var ch in ColumnLetter.Trim().ToUpperInvariant())
        {
            if (ch < 'A' || ch > 'Z')
            {
                throw new ArgumentException($"'{ColumnLetter}' is not a spreadsheet column letter.", nameof(ColumnLetter));
            }

            index = (index * 26) + (ch - 'A' + 1);
        }

        return index - 1;
    }
}

/// <summary>Port for reading code lists from external files (Excel .xlsx/.xls). Implemented in Infrastructure.</summary>
public interface ICodeSourceReader
{
    Task<IReadOnlyList<string>> ReadCodesAsync(
        Stream source,
        CodeSourceOptions? options = null,
        CancellationToken ct = default);

    /// <summary>
    /// Lists the sheets in a workbook together with the first few rows of each, so the user can
    /// choose a sheet and column before importing instead of having to remember their names.
    /// </summary>
    Task<IReadOnlyList<SheetPreview>> ListSheetsAsync(
        Stream source,
        int previewRowCount = 5,
        CancellationToken ct = default);
}
