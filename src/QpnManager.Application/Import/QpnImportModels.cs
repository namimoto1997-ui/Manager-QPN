namespace QpnManager.Application.Import;

public enum QpnImportRowStatus
{
    /// <summary>Empty line or table header; reported for transparency, never imported.</summary>
    Ignored = 0,

    /// <summary>Valid, new code that will be inserted on commit.</summary>
    New = 1,

    /// <summary>Same canonical code appeared earlier in the same batch.</summary>
    DuplicateInBatch = 2,

    /// <summary>Code already exists in the QPN list; the existing record is left untouched.</summary>
    AlreadyExists = 3,

    /// <summary>Not a valid QPN code under the configured conventions.</summary>
    Invalid = 4,
}

/// <summary>One row of an import preview. The UI shows this verbatim before anything is written.</summary>
public sealed record QpnImportRow(int LineNumber, string Raw, string? Code, QpnImportRowStatus Status, string? Message);

public sealed record QpnImportPreview(IReadOnlyList<QpnImportRow> Rows, string SourceLabel)
{
    public int TotalCount => Rows.Count;

    public int NewCount => Rows.Count(r => r.Status == QpnImportRowStatus.New);

    public int DuplicateInBatchCount => Rows.Count(r => r.Status == QpnImportRowStatus.DuplicateInBatch);

    public int ExistingCount => Rows.Count(r => r.Status == QpnImportRowStatus.AlreadyExists);

    public int InvalidCount => Rows.Count(r => r.Status == QpnImportRowStatus.Invalid);

    public int IgnoredCount => Rows.Count(r => r.Status == QpnImportRowStatus.Ignored);

    public bool HasNewCodes => NewCount > 0;

    public IReadOnlyList<string> NewCodes => Rows
        .Where(r => r.Status == QpnImportRowStatus.New && r.Code is not null)
        .Select(r => r.Code!)
        .ToList();
}

public sealed record QpnImportResult(
    long BatchId,
    int Inserted,
    int Skipped,
    int Invalid,
    IReadOnlyList<string> InsertedCodes);

/// <summary>
/// A sheet in a workbook, with enough of its first rows to let the user choose the right sheet and
/// column before importing. No document content is modified.
/// </summary>
public sealed record SheetPreview(
    string Name,
    int RowCount,
    int ColumnCount,
    IReadOnlyList<IReadOnlyList<string?>> PreviewRows);
