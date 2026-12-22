using System.Text;
using QpnManager.Application.Abstractions;
using QpnManager.Application.Scanning;
using QpnManager.Application.Workspace;

namespace QpnManager.Application.Search;

/// <summary>
/// Orchestrates read-only document content indexing into FTS5 and offline retrieval-augmented Q&A
/// with strict source citations (zero network calls, zero hallucinated quality conclusions).
/// </summary>
public sealed class DocumentSearchService
{
    private readonly IFileIndexStore _fileIndex;
    private readonly IDocumentTextExtractor _extractor;
    private readonly IDocumentSearchStore _searchStore;
    private readonly IWorkspaceStore _workspace;
    private readonly IClock _clock;

    public DocumentSearchService(
        IFileIndexStore fileIndex,
        IDocumentTextExtractor extractor,
        IDocumentSearchStore searchStore,
        IWorkspaceStore workspace,
        IClock? clock = null)
    {
        _fileIndex = fileIndex ?? throw new ArgumentNullException(nameof(fileIndex));
        _extractor = extractor ?? throw new ArgumentNullException(nameof(extractor));
        _searchStore = searchStore ?? throw new ArgumentNullException(nameof(searchStore));
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _clock = clock ?? SystemClock.Instance;
    }

    public async Task<IndexingSummary> IndexAllAvailableFilesAsync(CancellationToken ct = default)
    {
        var files = await _fileIndex.ListAvailableAsync(10_000, 0, ct);
        int scanned = 0, indexed = 0, unitsTotal = 0, failed = 0;

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if (!_extractor.CanExtract(file.Path))
            {
                continue;
            }

            scanned++;
            try
            {
                var units = await _extractor.ExtractAsync(file.Path, ct);
                await _searchStore.ReplaceFileContentAsync(file.Id, units, _clock.UtcNow, ct);
                indexed++;
                unitsTotal += units.Count;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                failed++;
            }
        }

        await _workspace.LogActivityAsync(
            "IndexFTS",
            $"Lập chỉ mục FTS5: {indexed}/{scanned} tệp ({unitsTotal} đoạn văn bản, lỗi {failed})",
            null,
            _clock.UtcNow,
            ct);

        return new IndexingSummary(scanned, indexed, unitsTotal, failed);
    }

    public Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int limit = 100, CancellationToken ct = default)
        => _searchStore.SearchAsync(query, limit, ct);

    public Task<int> CountIndexedFilesAsync(CancellationToken ct = default)
        => _searchStore.CountIndexedFilesAsync(ct);

    /// <summary>
    /// Offline local RAG assistant: synthesizes an evidence-backed answer strictly from local QPN records
    /// and FTS5 document snippets, attaching explicit citations for every claim.
    /// </summary>
    public async Task<AssistantAnswer> AskLocalAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new AssistantAnswer(
                string.Empty,
                "Nhập mã QPN, model, tên lỗi hoặc từ khóa cần tra cứu (chạy 100% cục bộ, có dẫn nguồn).",
                []);
        }

        var hits = await _searchStore.SearchAsync(query, limit: 30, ct);
        var citations = new List<AssistantCitation>();
        var qpnHits = hits.Where(h => h.SourceType == "QPN").ToList();
        var docHits = hits.Where(h => h.SourceType == "Nội dung (FTS5)").ToList();
        var fileHits = hits.Where(h => h.SourceType == "Tệp").ToList();

        foreach (var h in qpnHits.Take(10))
        {
            citations.Add(new AssistantCitation("Hồ sơ QPN", h.Title, h.Subtitle, h.Snippet, null));
        }

        foreach (var h in docHits.Take(15))
        {
            citations.Add(new AssistantCitation("Tài liệu", h.Title, h.UnitRef ?? "Nội dung", h.Snippet, h.FilePath));
        }

        foreach (var h in fileHits.Take(5))
        {
            if (citations.All(c => !string.Equals(c.FilePath, h.FilePath, StringComparison.OrdinalIgnoreCase)))
            {
                citations.Add(new AssistantCitation("Tên tệp", h.Title, h.Subtitle, h.Snippet, h.FilePath));
            }
        }

        if (citations.Count == 0)
        {
            return new AssistantAnswer(
                query,
                $"Không tìm thấy bằng chứng cục bộ nào khớp với \"{query}\". "
                + "Hãy kiểm tra lại từ khóa hoặc chạy 'Lập chỉ mục nội dung (FTS5)' trong mục Tìm kiếm toàn cục.",
                []);
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Kết quả phân tích cục bộ cho \"{query}\" (100% offline, dựa trên {citations.Count} nguồn xác thực):");
        sb.AppendLine();

        if (qpnHits.Count > 0)
        {
            sb.AppendLine($"• Hồ sơ QPN liên quan ({qpnHits.Count}):");
            foreach (var q in qpnHits.Take(5))
            {
                sb.AppendLine($"  - [{q.Title}] ({q.Subtitle}): {q.Snippet}");
            }

            sb.AppendLine();
        }

        if (docHits.Count > 0)
        {
            sb.AppendLine($"• Trích đoạn tài liệu khớp nội dung ({docHits.Count}):");
            foreach (var d in docHits.Take(5))
            {
                sb.AppendLine($"  - [{d.Title} — {d.UnitRef}]: {d.Snippet}");
            }

            sb.AppendLine();
        }

        sb.AppendLine("Lưu ý: Kết quả tổng hợp hoàn toàn từ dữ liệu nội bộ, không tự suy diễn kết luận chất lượng. Xem bảng Dẫn nguồn bên dưới để đối chiếu tệp gốc.");

        return new AssistantAnswer(query, sb.ToString().Trim(), citations);
    }
}
