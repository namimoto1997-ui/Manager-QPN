namespace QpnManager.Domain.Qpn;

/// <summary>
/// Structured QPN details required by Master Plan M02: model, part number, customer, process, date,
/// defect, quantity, cause. Stored as columns on <c>qpn_records</c> (migration v2), not as one blob.
/// </summary>
public sealed record QpnRecordDetails(
    string? Model,
    string? PartNumber,
    string? Customer,
    string? Process,
    DateOnly? OccurredOn,
    string? Defect,
    int? Quantity,
    string? Cause,
    string? Improvement = null)
{
    public static QpnRecordDetails Empty { get; } = new(null, null, null, null, null, null, null, null);
}
