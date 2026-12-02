namespace QpnManager.Domain.Qpn;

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

/// <summary>
/// Whether the linked documents for a QPN are all present. Independent of workflow and approval status.
/// Four states are required by Master Plan section 3: sufficient documents, missing the QPN document,
/// missing the countermeasure document, missing both.
/// </summary>
public enum DocumentCompleteness
{
    Unknown = 0,
    Complete = 1,
    MissingQpnDocument = 2,
    MissingCountermeasure = 3,
    MissingAll = 4,
}

/// <summary>Maps the presence of linked documents onto the four required completeness states.</summary>
public static class DocumentCompletenessRules
{
    public static DocumentCompleteness Evaluate(bool hasQpnDocuments, bool hasCountermeasureDocuments)
        => (hasQpnDocuments, hasCountermeasureDocuments) switch
        {
            (true, true) => DocumentCompleteness.Complete,
            (false, true) => DocumentCompleteness.MissingQpnDocument,
            (true, false) => DocumentCompleteness.MissingCountermeasure,
            _ => DocumentCompleteness.MissingAll,
        };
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
