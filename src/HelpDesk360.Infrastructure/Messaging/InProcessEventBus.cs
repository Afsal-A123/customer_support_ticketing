using HelpDesk360.Application.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HelpDesk360.Infrastructure.Messaging;

public sealed class InProcessEventBus : IEventBusPublisher
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<InProcessEventBus> _logger;

    public InProcessEventBus(IServiceProvider serviceProvider, ILogger<InProcessEventBus> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        using var scope = _logger.BeginScope(new Dictionary<string, object>
        {
            ["EventId"] = envelope.EventId,
            ["EventType"] = envelope.EventType,
            ["CorrelationId"] = envelope.CorrelationId
        });

        var consumers = _serviceProvider.GetServices<IIntegrationEventConsumer>();
        foreach (var consumer in consumers)
        {
            await consumer.HandleAsync(envelope, cancellationToken);
        }

        _logger.LogInformation(
            "Published integration event {EventType} ({EventId}, v{SchemaVersion})",
            envelope.EventType,
            envelope.EventId,
            envelope.SchemaVersion);
    }
}

public sealed class LoggingNotificationSender : INotificationSender
{
    private readonly ILogger<LoggingNotificationSender> _logger;

    public LoggingNotificationSender(ILogger<LoggingNotificationSender> logger)
    {
        _logger = logger;
    }

    public Task SendEscalationNotificationAsync(
        EscalationNotification notification,
        CancellationToken cancellationToken)
    {
        _logger.LogWarning(
            "SLA Escalation Notification [{EscalationType}/{BreachType}] Ticket={TicketNumber} ({TicketId}) TeamLead={TeamLeadUserId} Agent={AssignedAgentId} Deadline={DeadlineUtc} CorrelationId={CorrelationId}",
            notification.EscalationType,
            notification.BreachType,
            notification.TicketNumber,
            notification.TicketId,
            notification.TeamLeadUserId,
            notification.AssignedAgentId,
            notification.DeadlineUtc,
            notification.CorrelationId);

        return Task.CompletedTask;
    }
}
