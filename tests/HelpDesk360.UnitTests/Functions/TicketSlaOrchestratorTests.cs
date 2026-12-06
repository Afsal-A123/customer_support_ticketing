using FluentAssertions;
using HelpDesk360.Functions.Models;
using HelpDesk360.Functions.Orchestrators;
using Microsoft.DurableTask;
using NSubstitute;

namespace HelpDesk360.UnitTests.Functions;

public sealed class TicketSlaOrchestratorTests
{
    [Fact]
    public void BuildOrderedCheckpoints_ShouldOrderWarningAndBreachChronologically()
    {
        var baseTime = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var input = new TicketSlaWorkflowInput(
            Guid.NewGuid(),
            1,
            baseTime.AddMinutes(15),
            baseTime.AddMinutes(120),
            5,
            Guid.NewGuid());

        var checkpoints = TicketSlaOrchestrator.BuildOrderedCheckpoints(input);

        checkpoints.Should().HaveCount(4);
        checkpoints[0].FireAtUtc.Should().Be(baseTime.AddMinutes(10));
        checkpoints[0].BreachType.Should().Be("FirstResponse");
        checkpoints[1].FireAtUtc.Should().Be(baseTime.AddMinutes(15));
        checkpoints[1].BreachType.Should().Be("FirstResponse");
        checkpoints[2].FireAtUtc.Should().Be(baseTime.AddMinutes(115));
        checkpoints[2].BreachType.Should().Be("Resolution");
        checkpoints[3].FireAtUtc.Should().Be(baseTime.AddMinutes(120));
        checkpoints[3].BreachType.Should().Be("Resolution");
    }

    [Fact]
    public async Task RunTicketSlaClock_ShouldStopEarly_WhenSupersededEventArrives()
    {
        var baseTime = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var input = new TicketSlaWorkflowInput(
            Guid.NewGuid(),
            1,
            baseTime.AddMinutes(15),
            baseTime.AddMinutes(120),
            5,
            Guid.NewGuid());

        var context = Substitute.For<TaskOrchestrationContext>();
        context.GetInput<TicketSlaWorkflowInput>().Returns(input);
        context.CurrentUtcDateTime.Returns(baseTime.UtcDateTime);

        var neverTimer = new TaskCompletionSource<bool>();
        context.CreateTimer(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(neverTimer.Task);
        context.WaitForExternalEvent<bool>(TicketSlaOrchestrator.SupersededEventName)
            .Returns(Task.FromResult(true));

        await TicketSlaOrchestrator.RunTicketSlaClock(context);

        await context.DidNotReceiveWithAnyArgs()
            .CallActivityAsync<bool>(Arg.Any<TaskName>(), Arg.Any<object?>(), Arg.Any<TaskOptions?>());
    }

    [Fact]
    public async Task RunTicketSlaClock_ShouldInvokeAllFourActivities_WhenTimersComplete()
    {
        var baseTime = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
        var input = new TicketSlaWorkflowInput(
            Guid.NewGuid(),
            2,
            baseTime.AddMinutes(15),
            baseTime.AddMinutes(120),
            5,
            Guid.NewGuid());

        var context = Substitute.For<TaskOrchestrationContext>();
        context.GetInput<TicketSlaWorkflowInput>().Returns(input);
        context.CurrentUtcDateTime.Returns(baseTime.UtcDateTime);

        context.CreateTimer(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        context.WaitForExternalEvent<bool>(TicketSlaOrchestrator.SupersededEventName)
            .Returns(new TaskCompletionSource<bool>().Task);
        context.CallActivityAsync<bool>(Arg.Any<TaskName>(), Arg.Any<object?>(), Arg.Any<TaskOptions?>())
            .Returns(true);

        await TicketSlaOrchestrator.RunTicketSlaClock(context);

        await context.Received(4)
            .CallActivityAsync<bool>(Arg.Any<TaskName>(), Arg.Any<SlaEvaluationActivityInput>(), Arg.Any<TaskOptions?>());
    }
}
