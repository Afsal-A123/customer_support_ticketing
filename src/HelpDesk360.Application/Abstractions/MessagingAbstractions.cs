using HelpDesk360.Contracts.Tickets;

namespace HelpDesk360.Application.Abstractions;

public sealed record OutboxEnvelope(
    Guid EventId,
    int SchemaVersion,
    Guid CorrelationId,
    Guid? CausationId,
    string EventType,
    string PayloadJson,
    DateTimeOffset OccurredAtUtc);

public sealed record EscalationNotification(
    Guid TicketId,
    string TicketNumber,
    string EscalationType,
    string BreachType,
    Guid? AssignedAgentId,
    Guid TeamLeadUserId,
    DateTimeOffset DeadlineUtc,
    Guid CorrelationId);

public interface IEventBusPublisher
{
    Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken);
}

public interface IIntegrationEventConsumer
{
    string ConsumerName { get; }
    Task HandleAsync(OutboxEnvelope envelope, CancellationToken cancellationToken);
}

public interface INotificationSender
{
    Task SendEscalationNotificationAsync(EscalationNotification notification, CancellationToken cancellationToken);
}

public interface IOutboxProcessor
{
    Task<int> ProcessPendingAsync(int batchSize, CancellationToken cancellationToken);
}

public interface ISlaEscalationService
{
    Task<bool> EvaluateNearingBreachAsync(
        Guid ticketId,
        int expectedWorkflowVersion,
        string breachType,
        Guid correlationId,
        CancellationToken cancellationToken);

    Task<bool> EvaluateBreachAsync(
        Guid ticketId,
        int expectedWorkflowVersion,
        string breachType,
        Guid correlationId,
        CancellationToken cancellationToken);

    Task<int> EvaluatePendingSlasAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<TicketEscalationDto>> GetEscalationsAsync(
        Guid teamLeadUserId,
        bool unacknowledgedOnly,
        CancellationToken cancellationToken);

    Task<TicketEscalationDto> AcknowledgeEscalationAsync(
        Guid teamLeadUserId,
        Guid escalationId,
        CancellationToken cancellationToken);
}
