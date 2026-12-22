using ClosedXML.Excel;
using QpnManager.Application.Reporting;
using QpnManager.Application.Workspace;
using QpnManager.Domain.Qpn;

namespace QpnManager.Infrastructure.Reporting;

/// <summary>Generates multi-sheet quality reports (.xlsx) using ClosedXML.</summary>
public sealed class ExcelReportExporter : IReportExporter
{
    public Task<ReportSummary> ExportExcelAsync(
        string outputPath,
        IReadOnlyList<QpnOverviewItem> records,
        IReadOnlyList<DeadlineItem> deadlines,
        DateTimeOffset generatedAt,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(deadlines);

        return Task.Run(() => ExportCore(outputPath, records, deadlines, generatedAt, ct), ct);
    }

    private static ReportSummary ExportCore(
        string outputPath,
        IReadOnlyList<QpnOverviewItem> records,
        IReadOnlyList<DeadlineItem> deadlines,
        DateTimeOffset generatedAt,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var summary = new ReportSummary(
            TotalQpn: records.Count,
            CompleteDocs: records.Count(r => r.Completeness == DocumentCompleteness.Complete),
            MissingQpnDoc: records.Count(r => r.Completeness == DocumentCompleteness.MissingQpnDocument),
            MissingCountermeasure: records.Count(r => r.Completeness == DocumentCompleteness.MissingCountermeasure),
            MissingAll: records.Count(r => r.Completeness is DocumentCompleteness.MissingAll or DocumentCompleteness.Unknown),
            OverdueDeadlines: deadlines.Count(d => d.State == DeadlineState.Overdue),
            DueSoonDeadlines: deadlines.Count(d => d.State == DeadlineState.DueSoon),
            ClosedQpn: records.Count(r => r.Status == QpnWorkflowStatus.Closed));

        using var wb = new XLWorkbook();

        // Sheet 1: Summary
        var wsSummary = wb.Worksheets.Add("TongQuan");
        wsSummary.Cell(1, 1).Value = "BÁO CÁO CHẤT LƯỢNG QPN";
        wsSummary.Cell(1, 1).Style.Font.Bold = true;
        wsSummary.Cell(1, 1).Style.Font.FontSize = 14;
        wsSummary.Cell(2, 1).Value = "Thời điểm xuất";
        wsSummary.Cell(2, 2).Value = generatedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss");

        var rows = new (string Label, int Value)[]
        {
            ("Tổng số QPN", summary.TotalQpn),
            ("Đủ tài liệu (QPN + Đối sách)", summary.CompleteDocs),
            ("Thiếu tài liệu QPN", summary.MissingQpnDoc),
            ("Thiếu đối sách", summary.MissingCountermeasure),
            ("Thiếu cả hai / Chưa xác định", summary.MissingAll),
            ("QPN đã đóng", summary.ClosedQpn),
            ("Deadline quá hạn", summary.OverdueDeadlines),
            ("Deadline sắp đến hạn (≤3 ngày)", summary.DueSoonDeadlines),
        };

        wsSummary.Cell(4, 1).Value = "Chỉ tiêu";
        wsSummary.Cell(4, 2).Value = "Số lượng";
        wsSummary.Range(4, 1, 4, 2).Style.Font.Bold = true;
        for (var i = 0; i < rows.Length; i++)
        {
            wsSummary.Cell(5 + i, 1).Value = rows[i].Label;
            wsSummary.Cell(5 + i, 2).Value = rows[i].Value;
        }
        wsSummary.Columns().AdjustToContents();

        // Sheet 2: Full QPN List
        var wsAll = wb.Worksheets.Add("DanhSachQPN");
        WriteQpnHeader(wsAll);
        for (var i = 0; i < records.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            WriteQpnRow(wsAll, i + 2, records[i], generatedAt);
        }
        wsAll.Columns().AdjustToContents();

        // Sheet 3: Missing Documents
        var wsMissing = wb.Worksheets.Add("ThieuTaiLieu");
        WriteQpnHeader(wsMissing);
        var missingRow = 2;
        foreach (var r in records.Where(x => x.Completeness != DocumentCompleteness.Complete))
        {
            WriteQpnRow(wsMissing, missingRow++, r, generatedAt);
        }
        wsMissing.Columns().AdjustToContents();

        // Sheet 4: Deadlines
        var wsDeadlines = wb.Worksheets.Add("Deadlines");
        var dHeaders = new[] { "Mã QPN", "Loại", "Giai đoạn", "Hạn xử lý", "Trạng thái" };
        for (var c = 0; c < dHeaders.Length; c++)
        {
            wsDeadlines.Cell(1, c + 1).Value = dHeaders[c];
            wsDeadlines.Cell(1, c + 1).Style.Font.Bold = true;
        }

        for (var i = 0; i < deadlines.Count; i++)
        {
            var d = deadlines[i];
            wsDeadlines.Cell(i + 2, 1).Value = d.QpnCode;
            wsDeadlines.Cell(i + 2, 2).Value = d.Kind;
            wsDeadlines.Cell(i + 2, 3).Value = d.Stage.ToString();
            wsDeadlines.Cell(i + 2, 4).Value = d.DueAt.LocalDateTime.ToString("yyyy-MM-dd");
            wsDeadlines.Cell(i + 2, 5).Value = d.State.ToString();
        }
        wsDeadlines.Columns().AdjustToContents();

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        wb.SaveAs(outputPath);
        return summary;
    }

    private static void WriteQpnHeader(IXLWorksheet ws)
    {
        var headers = new[]
        {
            "Mã QPN", "Trạng thái", "Tài liệu", "Tệp QPN", "Tệp Đối sách",
            "Deadline", "Model", "Part Number", "Khách hàng", "Công đoạn",
            "Ngày phát sinh", "Lỗi", "Số lượng", "Nguyên nhân", "Ghi chú", "Nội dung cải tiến"
        };
        for (var c = 0; c < headers.Length; c++)
        {
            ws.Cell(1, c + 1).Value = headers[c];
            ws.Cell(1, c + 1).Style.Font.Bold = true;
        }
    }

    private static void WriteQpnRow(IXLWorksheet ws, int row, QpnOverviewItem item, DateTimeOffset now)
    {
        ws.Cell(row, 1).Value = item.Code;
        ws.Cell(row, 2).Value = item.Status.ToString();
        ws.Cell(row, 3).Value = item.Completeness.ToString();
        ws.Cell(row, 4).Value = item.QpnDocumentCount;
        ws.Cell(row, 5).Value = item.CountermeasureDocumentCount;
        ws.Cell(row, 6).Value = item.NextDueAt is null ? "" : $"{item.NextDueAt.Value.LocalDateTime:yyyy-MM-dd} ({item.ComputeDeadlineState(now)})";
        ws.Cell(row, 7).Value = item.Model ?? "";
        ws.Cell(row, 8).Value = item.PartNumber ?? "";
        ws.Cell(row, 9).Value = item.Customer ?? "";
        ws.Cell(row, 10).Value = item.Process ?? "";
        ws.Cell(row, 11).Value = item.OccurredOn?.ToString("yyyy-MM-dd") ?? "";
        ws.Cell(row, 12).Value = item.Defect ?? "";
        ws.Cell(row, 13).Value = item.Quantity?.ToString() ?? "";
        ws.Cell(row, 14).Value = item.Cause ?? "";
        ws.Cell(row, 15).Value = item.Note ?? "";
        ws.Cell(row, 16).Value = item.Improvement ?? "";
    }
}
