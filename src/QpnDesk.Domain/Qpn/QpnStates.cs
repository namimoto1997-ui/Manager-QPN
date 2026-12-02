namespace QpnDesk.Domain.Qpn;

/// <summary>
/// Workflow state of a QPN record. Deliberately separate from document completeness:
/// having all documents is not the same as having finished processing the QPN (UI requirement).
/// </summary>
public enum QpnWorkflowStatus
{
    New = 0,
    InProgress = 1,
    AwaitingCountermeasure = 2,
    UnderReview = 3,
    Closed = 4,
    Cancelled = 5,
}

/// <summary>Whether the linked documents for a QPN are all present. Independent of workflow status.</summary>
public enum DocumentCompleteness
{
    Unknown = 0,
    Missing = 1,
    Partial = 2,
    Complete = 3,
}

/// <summary>Deadline state, computed from the due date. Independent of completeness and workflow.</summary>
public enum DeadlineState
{
    None = 0,
    OnTrack = 1,
    DueSoon = 2,
    Overdue = 3,
    Completed = 4,
}
