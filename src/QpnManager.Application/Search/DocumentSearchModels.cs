namespace QpnManager.Application.Search;

/// <summary>One extracted unit of text from a local document (a slide, sheet, or text body).</summary>
public sealed record ExtractedTextUnit(string UnitType, string UnitRef, string Body);

/// <summary>Read-only text extraction from Office/text files; never modifies source files.</summary>
public interface IDocumentTextExtractor
{
    bool CanExtract(string filePath);

    Task<IReadOnlyList<ExtractedTextUnit>> ExtractAsync(string filePath, CancellationToken ct = default);
}

public sealed record SearchHit(
    string SourceType,
    string Title,
    string Subtitle,
    string Snippet,
    long? QpnId,
    long? FileIndexId,
    string? FilePath,
    string? UnitRef);

public sealed record IndexingSummary(int FilesScanned, int FilesIndexed, int UnitsStored, int Failed);

public interface IDocumentSearchStore
{
    Task ReplaceFileContentAsync(long fileIndexId, IReadOnlyList<ExtractedTextUnit> units, DateTimeOffset at, CancellationToken ct = default);

    Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int limit = 100, CancellationToken ct = default);

    Task<int> CountIndexedFilesAsync(CancellationToken ct = default);
}

public sealed record AssistantCitation(
    string ReferenceType,
    string CodeOrFile,
    string Location,
    string Excerpt,
    string? FilePath);

public sealed record AssistantAnswer(
    string Query,
    string Summary,
    IReadOnlyList<AssistantCitation> Citations);
