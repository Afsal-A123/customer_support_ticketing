namespace HelpDesk360.Contracts.Events;

public interface IIntegrationEvent
{
    Guid EventId { get; }
    int SchemaVersion { get; }
    Guid CorrelationId { get; }
    Guid? CausationId { get; }
    DateTimeOffset OccurredAtUtc { get; }
}

public sealed record TicketCreatedEvent(
    Guid EventId,
    int SchemaVersion,
    Guid CorrelationId,
    Guid? CausationId,
    Guid TicketId,
    string TicketNumber,
    Guid CustomerId,
    Guid PriorityId,
    Guid? AssignedAgentId,
    DateTimeOffset ResponseDueAtUtc,
    DateTimeOffset ResolutionDueAtUtc,
    DateTimeOffset OccurredAtUtc) : IIntegrationEvent;

public sealed record TicketAssignedEvent(
    Guid EventId,
    int SchemaVersion,
    Guid CorrelationId,
    Guid? CausationId,
    Guid TicketId,
    Guid AgentId,
    Guid TeamId,
    string Reason,
    DateTimeOffset OccurredAtUtc) : IIntegrationEvent;

public sealed record TicketReplyAddedEvent(
    Guid EventId,
    int SchemaVersion,
    Guid CorrelationId,
    Guid? CausationId,
    Guid TicketId,
    Guid ReplyId,
    Guid SenderUserId,
    string Visibility,
    DateTimeOffset OccurredAtUtc) : IIntegrationEvent;

public sealed record TicketStatusChangedEvent(
    Guid EventId,
    int SchemaVersion,
    Guid CorrelationId,
    Guid? CausationId,
    Guid TicketId,
    string PreviousStatus,
    string NewStatus,
    DateTimeOffset OccurredAtUtc) : IIntegrationEvent;

public sealed record TicketNearingBreachEvent(
    Guid EventId,
    int SchemaVersion,
    Guid CorrelationId,
    Guid? CausationId,
    Guid TicketId,
    string TicketNumber,
    Guid? AssignedAgentId,
    Guid TeamLeadUserId,
    DateTimeOffset DeadlineUtc,
    string BreachType,
    int WorkflowVersion,
    DateTimeOffset OccurredAtUtc) : IIntegrationEvent;

public sealed record SlaBreachedEvent(
    Guid EventId,
    int SchemaVersion,
    Guid CorrelationId,
    Guid? CausationId,
    Guid TicketId,
    string TicketNumber,
    Guid? AssignedAgentId,
    Guid TeamLeadUserId,
    DateTimeOffset DeadlineUtc,
    string BreachType,
    int WorkflowVersion,
    DateTimeOffset OccurredAtUtc) : IIntegrationEvent;

public sealed record TicketResolvedEvent(
    Guid EventId,
    int SchemaVersion,
    Guid CorrelationId,
    Guid? CausationId,
    Guid TicketId,
    bool IsResponseBreached,
    bool IsResolutionBreached,
    DateTimeOffset OccurredAtUtc) : IIntegrationEvent;

public sealed record TicketReopenedEvent(
    Guid EventId,
    int SchemaVersion,
    Guid CorrelationId,
    Guid? CausationId,
    Guid TicketId,
    int WorkflowVersion,
    string Reason,
    DateTimeOffset OccurredAtUtc) : IIntegrationEvent;
