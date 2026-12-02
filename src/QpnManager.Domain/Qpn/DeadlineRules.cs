namespace QpnManager.Domain.Qpn;

/// <summary>
/// Deadline stages required by Master Plan M09: received, containment, root cause,
/// corrective action, verification, closed. State is derived, never stored as a separate truth.
/// </summary>
public enum DeadlineStage
{
    Received = 0,
    Containment = 1,
    RootCause = 2,
    CorrectiveAction = 3,
    Verification = 4,
    Closed = 5,
}

/// <summary>Derives deadline state from the due date and stage; no clock is called implicitly.</summary>
public static class DeadlineRules
{
    public static readonly TimeSpan DueSoonWindow = TimeSpan.FromDays(3);

    public static DeadlineState Evaluate(DateTimeOffset? dueAt, DateTimeOffset now, DeadlineStage stage)
    {
        if (stage == DeadlineStage.Closed)
        {
            return DeadlineState.Completed;
        }

        if (dueAt is null)
        {
            return DeadlineState.None;
        }

        if (dueAt.Value <= now)
        {
            return DeadlineState.Overdue;
        }

        return dueAt.Value - now <= DueSoonWindow ? DeadlineState.DueSoon : DeadlineState.OnTrack;
    }

    public static DeadlineStage Next(DeadlineStage stage) => stage switch
    {
        DeadlineStage.Received => DeadlineStage.Containment,
        DeadlineStage.Containment => DeadlineStage.RootCause,
        DeadlineStage.RootCause => DeadlineStage.CorrectiveAction,
        DeadlineStage.CorrectiveAction => DeadlineStage.Verification,
        _ => DeadlineStage.Closed,
    };
}
