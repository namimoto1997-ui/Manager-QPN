using QpnManager.Application.Workspace;

namespace QpnManager.Application.Reporting;

public sealed record ReportSummary(
    int TotalQpn,
    int CompleteDocs,
    int MissingQpnDoc,
    int MissingCountermeasure,
    int MissingAll,
    int OverdueDeadlines,
    int DueSoonDeadlines,
    int ClosedQpn);

public interface IReportExporter
{
    Task<ReportSummary> ExportExcelAsync(
        string outputPath,
        IReadOnlyList<QpnOverviewItem> records,
        IReadOnlyList<DeadlineItem> deadlines,
        DateTimeOffset generatedAt,
        CancellationToken ct = default);
}
