namespace QpnDesk.Application.Import;

/// <summary>Port for reading code lists from external files (Excel .xlsx/.xls). Implemented in Infrastructure.</summary>
public interface ICodeSourceReader
{
    Task<IReadOnlyList<string>> ReadCodesAsync(Stream source, string? sheetName = null, CancellationToken ct = default);
}
