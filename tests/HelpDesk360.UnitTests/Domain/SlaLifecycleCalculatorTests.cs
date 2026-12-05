using FluentAssertions;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using HelpDesk360.Domain.Exceptions;
using HelpDesk360.Domain.Services;

namespace HelpDesk360.UnitTests.Domain;

public sealed class SlaLifecycleCalculatorTests
{
    [Fact]
    public void ApplyFirstPublicAgentResponse_ShouldRecordTimestampOnce_AndEvaluateBreach()
    {
        var created = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var sla = CreateSla(created, responseMinutes: 15, resolutionMinutes: 120);

        SlaLifecycleCalculator.ApplyFirstPublicAgentResponse(sla, created.AddMinutes(10));
        SlaLifecycleCalculator.ApplyFirstPublicAgentResponse(sla, created.AddMinutes(30));

        sla.FirstRespondedAtUtc.Should().Be(created.AddMinutes(10));
        sla.IsResponseBreached.Should().BeFalse();
    }

    [Fact]
    public void PauseAndResume_ShouldExtendDeadlinesByPausedSeconds()
    {
        var created = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var sla = CreateSla(created, responseMinutes: 15, resolutionMinutes: 120);

        SlaLifecycleCalculator.Pause(sla, created.AddMinutes(5));
        SlaLifecycleCalculator.Resume(sla, created.AddMinutes(25)); // paused 20 min = 1200s

        sla.TotalPausedSeconds.Should().Be(1200);
        sla.PausedAtUtc.Should().BeNull();
        sla.ResponseDueAtUtc.Should().Be(created.AddMinutes(35));
        sla.ResolutionDueAtUtc.Should().Be(created.AddMinutes(140));
    }

    [Fact]
    public void CompleteResolution_ShouldFlagBreach_WhenResolvedAfterDeadline()
    {
        var created = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var sla = CreateSla(created, responseMinutes: 15, resolutionMinutes: 120);
        SlaLifecycleCalculator.ApplyFirstPublicAgentResponse(sla, created.AddMinutes(5));

        SlaLifecycleCalculator.CompleteResolution(sla, created.AddMinutes(150));

        sla.ResolvedAtUtc.Should().Be(created.AddMinutes(150));
        sla.IsResponseBreached.Should().BeFalse();
        sla.IsResolutionBreached.Should().BeTrue();
    }

    [Fact]
    public void Reopen_ShouldIncrementWorkflowVersion_AndEnsureGraceWindow()
    {
        var created = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var sla = CreateSla(created, responseMinutes: 15, resolutionMinutes: 120);
        SlaLifecycleCalculator.CompleteResolution(sla, created.AddMinutes(130));

        var reopenAt = created.AddMinutes(140);
        SlaLifecycleCalculator.Reopen(sla, reopenAt);

        sla.ResolvedAtUtc.Should().BeNull();
        sla.WorkflowVersion.Should().Be(2);
        sla.ResolutionDueAtUtc.Should().Be(reopenAt.AddMinutes(SlaLifecycleCalculator.ReopenMinimumGraceMinutes));
    }

    [Fact]
    public void ValidateStatusTransition_ShouldThrow_WhenInvalid()
    {
        var act = () => SlaLifecycleCalculator.ValidateStatusTransition(TicketStatus.Closed, TicketStatus.InProgress);

        act.Should().Throw<DomainException>();
    }

    private static TicketSlaInstance CreateSla(DateTimeOffset created, int responseMinutes, int resolutionMinutes)
    {
        var (respDue, resDue) = SlaDeadlineCalculator.CalculateDeadlines(created, responseMinutes, resolutionMinutes);
        return new TicketSlaInstance
        {
            TicketId = Guid.NewGuid(),
            PolicySnapshotJson = "{}",
            ResponseDueAtUtc = respDue,
            ResolutionDueAtUtc = resDue
        };
    }
}
