using QpnManager.Domain.Qpn;
using Xunit;

namespace QpnManager.Tests.Domain;

public sealed class CompletenessAndDeadlineTests
{
    [Theory]
    [InlineData(true, true, DocumentCompleteness.Complete)]
    [InlineData(false, true, DocumentCompleteness.MissingQpnDocument)]
    [InlineData(true, false, DocumentCompleteness.MissingCountermeasure)]
    [InlineData(false, false, DocumentCompleteness.MissingAll)]
    public void Completeness_has_the_four_required_states(bool hasQpn, bool hasCountermeasure, DocumentCompleteness expected)
        => Assert.Equal(expected, DocumentCompletenessRules.Evaluate(hasQpn, hasCountermeasure));

    [Fact]
    public void Having_documents_is_not_the_same_as_finished_processing()
    {
        var complete = DocumentCompletenessRules.Evaluate(true, true);
        Assert.NotEqual(DocumentCompleteness.MissingAll, complete);
        Assert.NotEqual(QpnWorkflowStatus.Closed.ToString(), complete.ToString());
    }

    [Fact]
    public void Closed_stage_reports_completed_even_when_the_due_date_passed()
    {
        var now = DateTimeOffset.Parse("2026-12-02T00:00:00Z");
        var state = DeadlineRules.Evaluate(now.AddDays(-5), now, DeadlineStage.Closed);
        Assert.Equal(DeadlineState.Completed, state);
    }

    [Fact]
    public void Overdue_when_the_due_date_is_in_the_past()
    {
        var now = DateTimeOffset.Parse("2026-12-02T00:00:00Z");
        Assert.Equal(DeadlineState.Overdue, DeadlineRules.Evaluate(now.AddMinutes(-1), now, DeadlineStage.Verification));
    }

    [Fact]
    public void Due_soon_within_the_configured_window()
    {
        var now = DateTimeOffset.Parse("2026-12-02T00:00:00Z");
        Assert.Equal(DeadlineState.DueSoon, DeadlineRules.Evaluate(now.AddDays(1), now, DeadlineStage.RootCause));
        Assert.Equal(DeadlineState.OnTrack, DeadlineRules.Evaluate(now.AddDays(30), now, DeadlineStage.RootCause));
    }

    [Fact]
    public void Missing_due_date_is_not_overdue()
    {
        var now = DateTimeOffset.Parse("2026-12-02T00:00:00Z");
        Assert.Equal(DeadlineState.None, DeadlineRules.Evaluate(null, now, DeadlineStage.Containment));
    }

    [Fact]
    public void Stage_sequence_follows_the_required_order()
    {
        var stage = DeadlineStage.Received;
        foreach (var expected in new[]
                 {
                     DeadlineStage.Containment, DeadlineStage.RootCause, DeadlineStage.CorrectiveAction,
                     DeadlineStage.Verification, DeadlineStage.Closed, DeadlineStage.Closed,
                 })
        {
            stage = DeadlineRules.Next(stage);
            Assert.Equal(expected, stage);
        }
    }
}
