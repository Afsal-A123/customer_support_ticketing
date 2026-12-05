namespace HelpDesk360.Functions.Models;

public sealed record TicketSlaWorkflowInput(
    Guid TicketId,
    int WorkflowVersion,
    DateTimeOffset ResponseDueAtUtc,
    DateTimeOffset ResolutionDueAtUtc,
    int WarningThresholdMinutes,
    Guid CorrelationId);

public sealed record SlaEvaluationActivityInput(
    Guid TicketId,
    int WorkflowVersion,
    string BreachType,
    Guid CorrelationId);
