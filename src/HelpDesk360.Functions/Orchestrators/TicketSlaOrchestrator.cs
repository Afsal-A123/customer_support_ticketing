using HelpDesk360.Functions.Activities;
using HelpDesk360.Functions.Models;
using Microsoft.Azure.Functions.Worker;
using Microsoft.DurableTask;

namespace HelpDesk360.Functions.Orchestrators;

public sealed class TicketSlaOrchestrator
{
    public const string SupersededEventName = "SlaSuperseded";

    [Function(nameof(RunTicketSlaClock))]
    public static async Task RunTicketSlaClock(
        [OrchestrationTrigger] TaskOrchestrationContext context)
    {
        var input = context.GetInput<TicketSlaWorkflowInput>()
            ?? throw new InvalidOperationException("TicketSlaWorkflowInput is required.");

        using var cts = new CancellationTokenSource();
        var supersededTask = context.WaitForExternalEvent<bool>(SupersededEventName);

        var checkpoints = BuildOrderedCheckpoints(input);

        foreach (var checkpoint in checkpoints)
        {
            if (checkpoint.FireAtUtc > context.CurrentUtcDateTime)
            {
                var timerTask = context.CreateTimer(checkpoint.FireAtUtc.UtcDateTime, cts.Token);
                var completed = await Task.WhenAny(timerTask, supersededTask);
                if (completed == supersededTask)
                {
                    cts.Cancel();
                    return;
                }
            }

            var activityInput = new SlaEvaluationActivityInput(
                input.TicketId,
                input.WorkflowVersion,
                checkpoint.BreachType,
                input.CorrelationId);

            await context.CallActivityAsync<bool>(checkpoint.ActivityName, activityInput);
        }
    }

    public static IReadOnlyList<(DateTimeOffset FireAtUtc, string ActivityName, string BreachType)> BuildOrderedCheckpoints(
        TicketSlaWorkflowInput input)
    {
        var warningOffset = TimeSpan.FromMinutes(Math.Max(0, input.WarningThresholdMinutes));

        var checkpoints = new List<(DateTimeOffset FireAtUtc, string ActivityName, string BreachType)>
        {
            (input.ResponseDueAtUtc - warningOffset, nameof(SlaEvaluationActivities.EvaluateNearingBreachActivity), "FirstResponse"),
            (input.ResponseDueAtUtc, nameof(SlaEvaluationActivities.EvaluateBreachActivity), "FirstResponse"),
            (input.ResolutionDueAtUtc - warningOffset, nameof(SlaEvaluationActivities.EvaluateNearingBreachActivity), "Resolution"),
            (input.ResolutionDueAtUtc, nameof(SlaEvaluationActivities.EvaluateBreachActivity), "Resolution")
        };

        return checkpoints.OrderBy(c => c.FireAtUtc).ToList();
    }
}
