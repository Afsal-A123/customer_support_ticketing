using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Contracts.Events;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HelpDesk360.Infrastructure.Email;

public sealed class EmailNotificationEventConsumer : IIntegrationEventConsumer
{
    public string ConsumerName => nameof(EmailNotificationEventConsumer);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _dbContext;
    private readonly IEmailSender _emailSender;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<EmailNotificationEventConsumer> _logger;

    public EmailNotificationEventConsumer(
        AppDbContext dbContext,
        IEmailSender emailSender,
        TimeProvider timeProvider,
        ILogger<EmailNotificationEventConsumer> logger)
    {
        _dbContext = dbContext;
        _emailSender = emailSender;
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
            return;
        }

        var notifications = await BuildNotificationsAsync(envelope, cancellationToken);
        foreach (var email in notifications)
        {
            await _emailSender.SendAsync(email, cancellationToken);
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

    private async Task<List<EmailNotificationMessage>> BuildNotificationsAsync(
        OutboxEnvelope envelope,
        CancellationToken cancellationToken)
    {
        var results = new List<EmailNotificationMessage>();

        switch (envelope.EventType)
        {
            case nameof(TicketCreatedEvent):
            case "TicketCreated":
            {
                var ticketId = ExtractGuid(envelope.PayloadJson, "ticketId");
                if (!ticketId.HasValue) break;

                var info = await _dbContext.Tickets
                    .AsNoTracking()
                    .Where(t => t.Id == ticketId.Value)
                    .Select(t => new { t.Id, t.TicketNumber, t.Subject, CustomerUserId = t.Customer!.UserId })
                    .FirstOrDefaultAsync(cancellationToken);

                if (info is not null)
                {
                    var email = await GetUserEmailAsync(info.CustomerUserId, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(email))
                    {
                        results.Add(new EmailNotificationMessage(
                            email,
                            $"[{info.TicketNumber}] Ticket Created: {info.Subject}",
                            $"Your support ticket {info.TicketNumber} has been created and queued for support.",
                            info.Id,
                            envelope.CorrelationId));
                    }
                }
                break;
            }

            case nameof(TicketAssignedEvent):
            case "TicketAssigned":
            {
                var ticketId = ExtractGuid(envelope.PayloadJson, "ticketId");
                var agentId = ExtractGuid(envelope.PayloadJson, "agentId");
                if (!ticketId.HasValue || !agentId.HasValue) break;

                var info = await _dbContext.Tickets
                    .AsNoTracking()
                    .Where(t => t.Id == ticketId.Value)
                    .Select(t => new { t.Id, t.TicketNumber, t.Subject })
                    .FirstOrDefaultAsync(cancellationToken);

                var agentUserId = await _dbContext.Agents
                    .AsNoTracking()
                    .Where(a => a.Id == agentId.Value)
                    .Select(a => (Guid?)a.UserId)
                    .FirstOrDefaultAsync(cancellationToken);

                if (info is not null && agentUserId.HasValue)
                {
                    var email = await GetUserEmailAsync(agentUserId.Value, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(email))
                    {
                        results.Add(new EmailNotificationMessage(
                            email,
                            $"[{info.TicketNumber}] Ticket Assigned to You",
                            $"Ticket {info.TicketNumber} ({info.Subject}) has been assigned to you.",
                            info.Id,
                            envelope.CorrelationId));
                    }
                }
                break;
            }

            case nameof(TicketReplyAddedEvent):
            case "TicketReplyAdded":
            {
                var ticketId = ExtractGuid(envelope.PayloadJson, "ticketId");
                var senderUserId = ExtractGuid(envelope.PayloadJson, "senderUserId");
                var visibility = ExtractString(envelope.PayloadJson, "visibility");
                if (!ticketId.HasValue || !string.Equals(visibility, "Public", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                var info = await _dbContext.Tickets
                    .AsNoTracking()
                    .Where(t => t.Id == ticketId.Value)
                    .Select(t => new
                    {
                        t.Id,
                        t.TicketNumber,
                        t.Subject,
                        CustomerUserId = t.Customer!.UserId,
                        AgentUserId = t.AssignedAgent != null ? (Guid?)t.AssignedAgent.UserId : null
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (info is not null)
                {
                    var recipientUserId = senderUserId == info.CustomerUserId ? info.AgentUserId : info.CustomerUserId;
                    if (recipientUserId.HasValue)
                    {
                        var email = await GetUserEmailAsync(recipientUserId.Value, cancellationToken);
                        if (!string.IsNullOrWhiteSpace(email))
                        {
                            results.Add(new EmailNotificationMessage(
                                email,
                                $"[{info.TicketNumber}] New Reply on Ticket",
                                $"A new public reply was posted on ticket {info.TicketNumber} ({info.Subject}).",
                                info.Id,
                                envelope.CorrelationId));
                        }
                    }
                }
                break;
            }

            case nameof(TicketNearingBreachEvent):
            case nameof(SlaBreachedEvent):
            {
                var evt = envelope.EventType == nameof(TicketNearingBreachEvent)
                    ? (IIntegrationEvent?)JsonSerializer.Deserialize<TicketNearingBreachEvent>(envelope.PayloadJson, JsonOptions)
                    : JsonSerializer.Deserialize<SlaBreachedEvent>(envelope.PayloadJson, JsonOptions);

                if (evt is TicketNearingBreachEvent nearing)
                {
                    var leadEmail = await GetUserEmailAsync(nearing.TeamLeadUserId, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(leadEmail))
                    {
                        results.Add(new EmailNotificationMessage(
                            leadEmail,
                            $"[{nearing.TicketNumber}] SLA Nearing Breach ({nearing.BreachType})",
                            $"Ticket {nearing.TicketNumber} is nearing its {nearing.BreachType} SLA deadline ({nearing.DeadlineUtc:u}).",
                            nearing.TicketId,
                            envelope.CorrelationId));
                    }
                }
                else if (evt is SlaBreachedEvent breached)
                {
                    var leadEmail = await GetUserEmailAsync(breached.TeamLeadUserId, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(leadEmail))
                    {
                        results.Add(new EmailNotificationMessage(
                            leadEmail,
                            $"[{breached.TicketNumber}] SLA Breached ({breached.BreachType})",
                            $"Ticket {breached.TicketNumber} breached its {breached.BreachType} SLA deadline ({breached.DeadlineUtc:u}).",
                            breached.TicketId,
                            envelope.CorrelationId));
                    }
                }
                break;
            }

            default:
                _logger.LogDebug("No email template configured for event {EventType}.", envelope.EventType);
                break;
        }

        return results;
    }

    private Task<string?> GetUserEmailAsync(Guid userId, CancellationToken cancellationToken)
    {
        return _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.Email)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static Guid? ExtractGuid(string json, string propertyName)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase)
                    && Guid.TryParse(prop.Value.GetString(), out var id))
                {
                    return id;
                }
            }
        }
        catch
        {
            // Ignore malformed payload
        }

        return null;
    }

    private static string? ExtractString(string json, string propertyName)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    return prop.Value.GetString();
                }
            }
        }
        catch
        {
            // Ignore malformed payload
        }

        return null;
    }
}
