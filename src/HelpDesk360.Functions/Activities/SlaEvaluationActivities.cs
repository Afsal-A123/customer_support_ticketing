using HelpDesk360.Application.Abstractions;
using HelpDesk360.Functions.Models;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace HelpDesk360.Functions.Activities;

public sealed class SlaEvaluationActivities
{
    private readonly ISlaEscalationService _escalationService;
    private readonly ILogger<SlaEvaluationActivities> _logger;

    public SlaEvaluationActivities(
        ISlaEscalationService escalationService,
        ILogger<SlaEvaluationActivities> logger)
    {
        _escalationService = escalationService;
        _logger = logger;
    }

    [Function(nameof(EvaluateNearingBreachActivity))]
    public async Task<bool> EvaluateNearingBreachActivity(
        [ActivityTrigger] SlaEvaluationActivityInput input,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Evaluating nearing-breach for Ticket={TicketId} v{Version} ({BreachType}) CorrelationId={CorrelationId}",
            input.TicketId,
            input.WorkflowVersion,
            input.BreachType,
            input.CorrelationId);

        return await _escalationService.EvaluateNearingBreachAsync(
            input.TicketId,
            input.WorkflowVersion,
            input.BreachType,
            input.CorrelationId,
            cancellationToken);
    }

    [Function(nameof(EvaluateBreachActivity))]
    public async Task<bool> EvaluateBreachActivity(
        [ActivityTrigger] SlaEvaluationActivityInput input,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Evaluating breach for Ticket={TicketId} v{Version} ({BreachType}) CorrelationId={CorrelationId}",
            input.TicketId,
            input.WorkflowVersion,
            input.BreachType,
            input.CorrelationId);

        return await _escalationService.EvaluateBreachAsync(
            input.TicketId,
            input.WorkflowVersion,
            input.BreachType,
            input.CorrelationId,
            cancellationToken);
    }
}
