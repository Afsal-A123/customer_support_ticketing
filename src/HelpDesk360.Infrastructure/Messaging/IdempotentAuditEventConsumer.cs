using HelpDesk360.Application.Abstractions;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HelpDesk360.Infrastructure.Messaging;

public sealed class IdempotentAuditEventConsumer : IIntegrationEventConsumer
{
    public string ConsumerName => nameof(IdempotentAuditEventConsumer);

    private readonly AppDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IdempotentAuditEventConsumer> _logger;

    public IdempotentAuditEventConsumer(
        AppDbContext dbContext,
        TimeProvider timeProvider,
        ILogger<IdempotentAuditEventConsumer> logger)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task HandleAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
    {
        var alreadyProcessed = await _dbContext.ProcessedEvents
            .AsNoTracking()
            .AnyAsync(
                e => e.EventId == envelope.EventId && e.ConsumerName == ConsumerName,
                cancellationToken);

        if (alreadyProcessed)
        {
            _logger.LogDebug(
                "Skipping duplicate event {EventId} for consumer {ConsumerName} (CorrelationId={CorrelationId}).",
                envelope.EventId,
                ConsumerName,
                envelope.CorrelationId);
            return;
        }

        _dbContext.ProcessedEvents.Add(new ProcessedEvent
        {
            Id = Guid.NewGuid(),
            EventId = envelope.EventId,
            ConsumerName = ConsumerName,
            EventType = envelope.EventType,
            ProcessedAtUtc = _timeProvider.GetUtcNow()
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
