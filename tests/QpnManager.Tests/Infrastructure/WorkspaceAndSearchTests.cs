using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using QpnManager.Application.Import;
using QpnManager.Application.Scanning;
using QpnManager.Application.Search;
using QpnManager.Domain.Qpn;
using QpnManager.Infrastructure.Files;
using QpnManager.Infrastructure.Reporting;
using QpnManager.Infrastructure.Scanning;
using QpnManager.Infrastructure.Search;
using QpnManager.Infrastructure.Sqlite;
using QpnManager.Infrastructure.Workspace;
using Xunit;

namespace QpnManager.Tests.Infrastructure;

public sealed class WorkspaceAndSearchTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qpn-desk-workspace", Guid.NewGuid().ToString("N"));
    private readonly SqliteConnectionFactory _factory;
    private readonly SqliteQpnRepository _repository;
    private readonly SqliteWorkspaceStore _workspace;
    private readonly SqliteFileIndexStore _fileIndex;

    public WorkspaceAndSearchTests()
    {
        Directory.CreateDirectory(_root);
        _factory = new SqliteConnectionFactory(Path.Combine(_root, "data", "qpn.db"));
        _repository = new SqliteQpnRepository(_factory);
        _repository.EnsureSchemaAsync().GetAwaiter().GetResult();
        _workspace = new SqliteWorkspaceStore(_factory);
        _fileIndex = new SqliteFileIndexStore(_factory);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Batch_final_preserves_existing_fields_skips_conflicts_and_rechecks_links()
    {
        var folder = Environment.GetEnvironmentVariable("QPN_OCR_FIXTURES");
        if (string.IsNullOrEmpty(folder)) return;
        var docs = Directory.CreateDirectory(Path.Combine(_root, "batch")).FullName;
        var codes = File.ReadAllLines(Path.Combine(folder, "Danh-sach.txt"));
        var import = new QpnImportService(_repository);
        await import.CommitAsync(await import.PreviewPasteAsync(string.Join("\n", codes)));
        foreach (var file in Directory.GetFiles(folder, "*.pptx"))
            File.Copy(file, Path.Combine(docs, Path.GetFileName(file)));
        File.Copy(Path.Combine(docs, "261201003_Final.pptx"), Path.Combine(docs, "261201003_Final2.pptx"));
        var now = DateTimeOffset.UtcNow;
        await new FolderIndexer(_fileIndex, new LocalFileSource()).ScanAsync(docs, ScanOptions.Immediate);
        foreach (var file in await _fileIndex.ListAvailableAsync(100,0))
        {
            var record = (await _repository.FindAsync(file.FileName[..9]))!;
            await _workspace.AddOrConfirmLinkAsync(record.Id, file.Id, "Countermeasure", "batch-test", null, now);
        }
        await _repository.SaveDetailsAsync(codes[0], QpnRecordDetails.Empty with { Cause = "Đã nhập", Model = "A" }, now);
        await _repository.SaveDetailsAsync(codes[4], QpnRecordDetails.Empty with { Improvement = "Giữ lại" }, now);
        var batch = new FinalBatch(_factory);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => batch.PreviewAsync(token: new CancellationToken(true)));
        var rows = await batch.PreviewAsync();
        Assert.Equal(5, rows.Count);
        Assert.False(rows[2].Changed(true));
        Assert.Equal("Đã nhập", rows[0].Cause(false));
        Assert.Equal("Đầu gá bị mòn.", rows[0].Cause(true));
        Assert.Equal("Giữ lại", rows[4].Improvement(true));
        Assert.Null((await _repository.GetDetailsAsync(codes[0]))!.Improvement);
        await _workspace.RemoveLinkAsync(rows[1].Source.Id, rows[1].Source.FileId, "Countermeasure", "test", null, now);
        await File.AppendAllTextAsync(rows[3].Source.Path, "changed");
        Assert.Equal(2, await batch.SaveAsync(rows, false));
        Assert.Equal(0, await batch.SaveAsync(rows, false));
        var saved = (await _repository.GetDetailsAsync(codes[0]))!;
        Assert.Equal("A", saved.Model);
        Assert.Equal("Đã nhập", saved.Cause);
        Assert.Equal("Thay đầu gá mới.", saved.Improvement);
        Assert.Equal("Giữ lại", (await _repository.GetDetailsAsync(codes[4]))!.Improvement);
        Assert.Null((await _repository.GetDetailsAsync(codes[1]))!.Cause);
        Assert.Null((await _repository.GetDetailsAsync(codes[3]))!.Cause);
        var again = await batch.PreviewAsync();
        Assert.Equal(1, await batch.SaveAsync(again.Where(x => x.Source.Code == codes[0]), true));
        Assert.Equal("Đầu gá bị mòn.", (await _repository.GetDetailsAsync(codes[0]))!.Cause);
    }

    [Fact]
    public async Task Edit_preserves_suffix_source_and_type_and_rejects_detached_link()
    {
        var import = new QpnImportService(_repository);
        await import.CommitAsync(await import.PreviewPasteAsync("261130004-VOC\n261130004"));
        var target = (await _repository.FindAsync("261130004-VOC"))!;
        var other = (await _repository.FindAsync("261130004"))!;
        var path = Path.Combine(_root, "261130004-VOC.pptx");
        await File.WriteAllTextAsync(path, "original");
        var now = DateTimeOffset.UtcNow;
        await _fileIndex.ApplyAsync([FileIndexChange.Add(new(path, Path.GetFileName(path), ".pptx", 8, now, null, true))], now);
        var file = (await _fileIndex.ListAvailableAsync(1, 0)).Single();
        await _workspace.AddOrConfirmLinkAsync(target.Id, file.Id, "Countermeasure", "test", null, now);
        var source = (await _workspace.ListLinksForQpnAsync(target.Id)).Single();
        using var data = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(data, System.IO.Compression.ZipArchiveMode.Create, true))
            zip.CreateEntry("ppt/presentation.xml");
        var name = await _workspace.SaveEditedPresentationAsync(source, data.ToArray());
        var saved = (await _workspace.ListLinksForQpnAsync(target.Id)).Single(x => x.FileName == name);
        Assert.Equal("Countermeasure", saved.LinkType);
        Assert.Equal(data.ToArray(), await File.ReadAllBytesAsync(saved.FilePath));
        Assert.Equal("original", await File.ReadAllTextAsync(path));
        Assert.Empty(await _workspace.ListLinksForQpnAsync(other.Id));
        await _workspace.RemoveLinkAsync(target.Id, file.Id, source.LinkType, "test", null, now);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _workspace.SaveEditedPresentationAsync(source, data.ToArray()));
        Assert.Single(await _workspace.ListLinksForQpnAsync(target.Id));
    }

    [Fact]
    public async Task Workspace_tracks_links_completeness_deadlines_versions_settings_and_activity()
    {
        var now = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
        var import = new QpnImportService(_repository);
        var preview = await import.PreviewPasteAsync("261130004-VOC\n261121001");
        await import.CommitAsync(preview);

        var qpn = (await _repository.FindAsync("261130004-VOC"))!;
        await _workspace.UpdateQpnWorkflowAsync(qpn.Id, QpnWorkflowStatus.AwaitingCountermeasure, "Chờ đối sách", isPinned: true, isArchived: false, now);

        var docsDir = Path.Combine(_root, "docs");
        Directory.CreateDirectory(docsDir);
        var qpnFile = Path.Combine(docsDir, "261130004-VOC.txt");
        var cmFile = Path.Combine(docsDir, "261130004-VOC_CM.txt");
        await File.WriteAllTextAsync(qpnFile, "Lỗi hàn hở chân IC trên model X200");
        await File.WriteAllTextAsync(cmFile, "Đối sách tăng nhiệt độ lò reflow lên 245C");

        var indexer = new FolderIndexer(_fileIndex, new LocalFileSource());
        await indexer.ScanAsync(docsDir, ScanOptions.Immediate);

        var indexedFiles = await _fileIndex.ListAvailableAsync(100, 0);
        Assert.Equal(2, indexedFiles.Count);

        var f1 = indexedFiles.Single(f => f.FileName == "261130004-VOC.txt");
        var f2 = indexedFiles.Single(f => f.FileName == "261130004-VOC_CM.txt");

        await _workspace.AddOrConfirmLinkAsync(qpn.Id, f1.Id, "Qpn", "tester", "QPN doc", now);
        var afterOne = (await _workspace.ListOverviewAsync()).Single(x => x.Id == qpn.Id);
        Assert.Equal(DocumentCompleteness.MissingCountermeasure, afterOne.Completeness);

        await _workspace.AddOrConfirmLinkAsync(qpn.Id, f2.Id, "Countermeasure", "tester", "CM doc", now);
        var afterBoth = (await _workspace.ListOverviewAsync()).Single(x => x.Id == qpn.Id);
        Assert.Equal(DocumentCompleteness.Complete, afterBoth.Completeness);
        Assert.Equal(2, afterBoth.TotalDocumentCount);

        var deadlineId = await _workspace.AddDeadlineAsync(qpn.Id, "Countermeasure", now.AddDays(-1), DeadlineStage.CorrectiveAction, now);
        var deadlines = await _workspace.ListDeadlinesAsync(now);
        Assert.Single(deadlines);
        Assert.Equal(DeadlineState.Overdue, deadlines[0].State);

        await _workspace.UpdateDeadlineStageAsync(deadlineId, DeadlineStage.Closed, null, now);
        Assert.Equal(DeadlineState.Completed, (await _workspace.ListDeadlinesAsync(now))[0].State);

        var versionCount = await _workspace.SyncDocumentVersionsAsync(now);
        Assert.Equal(2, versionCount);
        var versions = await _workspace.ListDocumentVersionsAsync();
        await _workspace.UpdateVersionLabelAsync(versions[0].Id, "Approved");
        Assert.Contains(await _workspace.ListDocumentVersionsAsync(), v => v.VersionLabel == "Approved");

        await _workspace.SetSettingAsync("theme", "dark", now);
        Assert.Equal("dark", await _workspace.GetSettingAsync("theme"));

        var activity = await _workspace.ListActivityAsync();
        Assert.NotEmpty(activity);
    }

    [Fact]
    public async Task Fts5_search_and_local_assistant_return_grounded_citations_without_modifying_sources()
    {
        var docsDir = Path.Combine(_root, "docs-fts");
        Directory.CreateDirectory(docsDir);
        var xlsxPath = Path.Combine(docsDir, "261130004-VOC_Report.xlsx");

        using (var wb = new XLWorkbook())
        {
            var ws = wb.Worksheets.Add("Summary");
            ws.Cell(1, 1).Value = "QPN";
            ws.Cell(1, 2).Value = "Defect";
            ws.Cell(2, 1).Value = "261130004-VOC";
            ws.Cell(2, 2).Value = "Solder bridge on connector J5";
            wb.SaveAs(xlsxPath);
        }

        var hashBefore = await FileFingerprint.ComputeSha256Async(xlsxPath);

        var indexer = new FolderIndexer(_fileIndex, new LocalFileSource());
        await indexer.ScanAsync(docsDir, ScanOptions.Immediate);

        var searchStore = new SqliteDocumentSearchStore(_factory);
        var searchService = new DocumentSearchService(_fileIndex, new OpenXmlDocumentTextExtractor(), searchStore, _workspace);
        var summary = await searchService.IndexAllAvailableFilesAsync();

        Assert.Equal(1, summary.FilesIndexed);
        Assert.True(summary.UnitsStored >= 1);

        var hits = await searchService.SearchAsync("Solder bridge");
        Assert.Contains(hits, h => h.SourceType == "Nội dung (FTS5)" && h.UnitRef == "Sheet: Summary");

        // Hyphenated QPN code must not break FTS5 query syntax.
        var codeHits = await searchService.SearchAsync("261130004-VOC");
        Assert.NotEmpty(codeHits);

        var answer = await searchService.AskLocalAsync("connector J5");
        Assert.NotEmpty(answer.Citations);
        Assert.Contains("Sheet: Summary", answer.Summary);

        var hashAfter = await FileFingerprint.ComputeSha256Async(xlsxPath);
        Assert.Equal(hashBefore, hashAfter);
    }

    [Fact]
    public async Task Excel_report_exporter_creates_four_sheets_with_real_counts()
    {
        var now = DateTimeOffset.UtcNow;
        var import = new QpnImportService(_repository);
        await import.CommitAsync(await import.PreviewPasteAsync("261130004-VOC\n261121001"));

        var overview = await _workspace.ListOverviewAsync();
        var deadlines = await _workspace.ListDeadlinesAsync(now);
        var outPath = Path.Combine(_root, "reports", "qpn-report.xlsx");

        var exporter = new ExcelReportExporter();
        var summary = await exporter.ExportExcelAsync(outPath, overview, deadlines, now);

        Assert.Equal(2, summary.TotalQpn);
        Assert.True(File.Exists(outPath));

        using var wb = new XLWorkbook(outPath);
        Assert.Equal(4, wb.Worksheets.Count);
        Assert.True(wb.Worksheets.Contains("TongQuan"));
        Assert.True(wb.Worksheets.Contains("DanhSachQPN"));
        Assert.True(wb.Worksheets.Contains("ThieuTaiLieu"));
        Assert.True(wb.Worksheets.Contains("Deadlines"));
    }
}
