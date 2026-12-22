using QpnManager.Domain.Qpn;

namespace QpnManager.Application.Workspace;

public sealed record QpnOverviewItem(
    long Id,
    string Code,
    QpnWorkflowStatus Status,
    DocumentCompleteness Completeness,
    string? Note,
    bool IsPinned,
    bool IsArchived,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Model,
    string? PartNumber,
    string? Customer,
    string? Process,
    DateOnly? OccurredOn,
    string? Defect,
    int? Quantity,
    string? Cause,
    int QpnDocumentCount,
    int CountermeasureDocumentCount,
    DateTimeOffset? NextDueAt,
    DeadlineStage? NextDeadlineStage,
    string? Improvement = null)
{
    public int TotalDocumentCount => QpnDocumentCount + CountermeasureDocumentCount;

    public DeadlineState ComputeDeadlineState(DateTimeOffset now)
        => NextDeadlineStage is null
            ? DeadlineState.None
            : DeadlineRules.Evaluate(NextDueAt, now, NextDeadlineStage.Value);
}

public sealed record LinkedDocumentItem(
    long LinkId,
    long QpnId,
    string QpnCode,
    long FileIndexId,
    string FileName,
    string FilePath,
    string Extension,
    long SizeBytes,
    bool IsAvailable,
    string LinkType,
    bool IsConfirmed,
    DateTimeOffset CreatedAt);

public sealed record ImportBatchRecord(
    long Id,
    string SourceLabel,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    int Added,
    int Skipped,
    int Invalid,
    string Status);

public sealed record DeadlineItem(
    long Id,
    long QpnId,
    string QpnCode,
    string Kind,
    DateTimeOffset DueAt,
    DeadlineStage Stage,
    DeadlineState State,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record DocumentVersionItem(
    long Id,
    long FileIndexId,
    string FileName,
    string FilePath,
    string? VersionLabel,
    string Sha256,
    DateTimeOffset CreatedAt);

public sealed record ActivityLogItem(
    string Source,
    string Kind,
    string Message,
    string? Details,
    DateTimeOffset CreatedAt);

public sealed record BackupHistoryItem(
    long Id,
    string Path,
    long SizeBytes,
    string Status,
    DateTimeOffset CreatedAt);

/// <summary>
/// Unified persistence port for workspace modules: QPN workflow/overview, countermeasure links,
/// import batches, deadlines, document versions, activity logs, backups, and settings.
/// </summary>
public interface IWorkspaceStore
{
    Task<IReadOnlyList<QpnOverviewItem>> ListOverviewAsync(bool includeArchived = false, int limit = 2000, CancellationToken ct = default);

    Task UpdateQpnWorkflowAsync(
        long qpnId,
        QpnWorkflowStatus newStatus,
        string? note,
        bool isPinned,
        bool isArchived,
        DateTimeOffset at,
        CancellationToken ct = default);

    Task RecalculateAllCompletenessAsync(DateTimeOffset at, CancellationToken ct = default);

    Task<IReadOnlyList<LinkedDocumentItem>> ListLinksForQpnAsync(long qpnId, CancellationToken ct = default);

    Task<IReadOnlyList<LinkedDocumentItem>> ListAllLinksAsync(string? linkType = null, int limit = 2000, CancellationToken ct = default);

    Task AddOrConfirmLinkAsync(
        long qpnId,
        long fileIndexId,
        string linkType,
        string actor,
        string? reason,
        DateTimeOffset at,
        CancellationToken ct = default);

    Task RemoveLinkAsync(
        long qpnId,
        long fileIndexId,
        string linkType,
        string actor,
        string? reason,
        DateTimeOffset at,
        CancellationToken ct = default);

    Task<IReadOnlyList<ImportBatchRecord>> ListImportBatchesAsync(int limit = 100, CancellationToken ct = default);

    Task<IReadOnlyList<DeadlineItem>> ListDeadlinesAsync(DateTimeOffset now, CancellationToken ct = default);

    Task<long> AddDeadlineAsync(long qpnId, string kind, DateTimeOffset dueAt, DeadlineStage stage, DateTimeOffset now, CancellationToken ct = default);

    Task UpdateDeadlineStageAsync(long deadlineId, DeadlineStage stage, DateTimeOffset? dueAt, DateTimeOffset now, CancellationToken ct = default);

    Task DeleteDeadlineAsync(long deadlineId, CancellationToken ct = default);

    Task<int> SyncDocumentVersionsAsync(DateTimeOffset at, CancellationToken ct = default);

    Task<IReadOnlyList<DocumentVersionItem>> ListDocumentVersionsAsync(int limit = 500, CancellationToken ct = default);

    Task UpdateVersionLabelAsync(long versionId, string label, CancellationToken ct = default);

    Task LogActivityAsync(string kind, string message, string? payload, DateTimeOffset at, CancellationToken ct = default);

    Task<IReadOnlyList<ActivityLogItem>> ListActivityAsync(int limit = 300, CancellationToken ct = default);

    Task RecordBackupAsync(string path, long sizeBytes, string status, DateTimeOffset at, CancellationToken ct = default);

    Task<IReadOnlyList<BackupHistoryItem>> ListBackupsAsync(int limit = 50, CancellationToken ct = default);

    Task<string?> GetSettingAsync(string key, CancellationToken ct = default);

    Task SetSettingAsync(string key, string value, DateTimeOffset at, CancellationToken ct = default);

    Task<IReadOnlyDictionary<string, string>> GetAllSettingsAsync(CancellationToken ct = default);
}
