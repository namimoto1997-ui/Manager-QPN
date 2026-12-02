namespace QpnManager.Application.Import;

/// <summary>
/// Selection for reading a code list from a workbook. Master Plan M01 requires choosing sheet and column,
/// because a real QPN workbook contains more than one column of text.
/// </summary>
public sealed record CodeSourceOptions(string? SheetName = null, int? ColumnIndex = null, string? ColumnLetter = null)
{
    /// <summary>Converts a spreadsheet letter ("A", "AB") to a zero-based column index.</summary>
    public int? ResolveColumnIndex()
    {
        if (ColumnIndex is not null)
        {
            return ColumnIndex;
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
}
