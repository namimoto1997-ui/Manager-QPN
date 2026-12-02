namespace QpnManager.Domain.Qpn;

/// <summary>A persisted QPN record. Source documents are referenced by link, never copied into the database.</summary>
public sealed record QpnRecord(
    long Id,
    QpnIdentifier Identifier,
    QpnWorkflowStatus Status,
    DocumentCompleteness Completeness,
    string? Note,
    bool IsPinned,
    bool IsArchived,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public string Code => Identifier.Code;
}
