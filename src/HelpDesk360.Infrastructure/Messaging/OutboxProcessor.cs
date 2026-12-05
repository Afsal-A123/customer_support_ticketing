using HelpDesk360.Application.Abstractions;
using HelpDesk360.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HelpDesk360.Infrastructure.Messaging;

public sealed class OutboxProcessor : IOutboxProcessor
{
    public const int MaxRetries = 5;

    private readonly AppDbContext _dbContext;
    private readonly IEventBusPublisher _publisher;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OutboxProcessor> _logger;

    public OutboxProcessor(
        AppDbContext dbContext,
        IEventBusPublisher publisher,
        TimeProvider timeProvider,
        ILogger<OutboxProcessor> logger)
    {
        _dbContext = dbContext;
        _publisher = publisher;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<int> ProcessPendingAsync(int batchSize, CancellationToken cancellationToken)
    {
        var pending = await _dbContext.OutboxMessages
            .Where(m => m.ProcessedAtUtc == null && m.DeadLetteredAtUtc == null)
            .OrderBy(m => m.CreatedAtUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        var processedCount = 0;

        foreach (var message in pending)
        {
            var envelope = new OutboxEnvelope(
                message.EventId,
                message.SchemaVersion,
                message.CorrelationId,
                message.CausationId,
                message.EventType,
                message.PayloadJson,
                message.CreatedAtUtc);

            try
            {
                await _publisher.PublishAsync(envelope, cancellationToken);
                message.ProcessedAtUtc = _timeProvider.GetUtcNow();
                message.LastError = null;
                processedCount++;
            }
            catch (Exception ex)
            {
                message.RetryCount += 1;
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;

                if (message.RetryCount >= MaxRetries)
                {
                    message.DeadLetteredAtUtc = _timeProvider.GetUtcNow();
                    _logger.LogError(
                        ex,
                        "Outbox message {OutboxId} ({EventType}, EventId={EventId}) dead-lettered after {Retries} retries.",
                        message.Id,
                        message.EventType,
                        message.EventId,
                        message.RetryCount);
                }
                else
                {
                    _logger.LogWarning(
                        ex,
                        "Failed to publish outbox message {OutboxId} ({EventType}, attempt {RetryCount}/{MaxRetries}).",
                        message.Id,
                        message.EventType,
                        message.RetryCount,
                        MaxRetries);
                }
            }
        }

        if (pending.Count > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return processedCount;
    }
}
