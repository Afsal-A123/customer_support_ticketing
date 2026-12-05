using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Contracts.Events;
using HelpDesk360.Contracts.Tickets;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using HelpDesk360.Domain.Services;
using HelpDesk360.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.Infrastructure.Messaging;

public sealed class SlaEscalationService : ISlaEscalationService
{
    private readonly AppDbContext _dbContext;
    private readonly INotificationSender _notificationSender;
    private readonly TimeProvider _timeProvider;

    public SlaEscalationService(
        AppDbContext dbContext,
        INotificationSender notificationSender,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _notificationSender = notificationSender;
        _timeProvider = timeProvider;
    }

    public async Task<bool> EvaluateNearingBreachAsync(
        Guid ticketId,
        int expectedWorkflowVersion,
        string breachType,
        Guid correlationId,
        CancellationToken cancellationToken)
    {
        var ticket = await LoadTicketWithSlaAsync(ticketId, cancellationToken);
        if (ticket?.SlaInstance is null || !IsWorkflowActiveAndCurrent(ticket, expectedWorkflowVersion, breachType))
        {
            return false;
        }

        var now = _timeProvider.GetUtcNow();
        var deadline = GetDeadline(ticket.SlaInstance, breachType);
        var warningMinutes = TicketDetailQueryHelper.ExtractWarningMinutes(ticket.SlaInstance.PolicySnapshotJson);
        var warningAt = SlaDeadlineCalculator.CalculateWarningAtUtc(deadline, warningMinutes);

        if (now < warningAt || now >= deadline)
        {
            return false;
        }

        var marker = $"[v{expectedWorkflowVersion}:{breachType}]";
        var alreadyEscalated = await _dbContext.TicketEscalations
            .AsNoTracking()
            .AnyAsync(e =>
                e.TicketId == ticket.Id &&
                e.EscalationType == EscalationType.NearingBreach &&
                e.Reason.Contains(marker),
                cancellationToken);

        if (alreadyEscalated)
        {
            return false;
        }

        var teamLeadUserId = await ResolveTeamLeadUserIdAsync(ticket, cancellationToken);
        if (teamLeadUserId is null)
        {
            return false;
        }

        var reason = $"{breachType} SLA nearing breach (due {deadline:u}) {marker}";
        _dbContext.TicketEscalations.Add(new TicketEscalation
        {
            Id = Guid.NewGuid(),
            TicketId = ticket.Id,
            TeamLeadUserId = teamLeadUserId.Value,
            EscalationType = EscalationType.NearingBreach,
            Reason = reason,
            CreatedAtUtc = now
        });

        var evt = new TicketNearingBreachEvent(
            Guid.NewGuid(),
            1,
            correlationId,
            null,
            ticket.Id,
            ticket.TicketNumber,
            ticket.AssignedAgentId,
            teamLeadUserId.Value,
            deadline,
            breachType,
            expectedWorkflowVersion,
            now);

        var payloadJson = JsonSerializer.Serialize(evt);
        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = nameof(TicketNearingBreachEvent),
            ActorUserId = null,
            PayloadJson = payloadJson,
            CreatedAtUtc = now
        });

        _dbContext.OutboxMessages.Add(new OutboxMessage
        {
            EventId = evt.EventId,
            SchemaVersion = evt.SchemaVersion,
            CorrelationId = evt.CorrelationId,
            CausationId = evt.CausationId,
            EventType = nameof(TicketNearingBreachEvent),
            PayloadJson = payloadJson,
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        await _notificationSender.SendEscalationNotificationAsync(
            new EscalationNotification(
                ticket.Id,
                ticket.TicketNumber,
                nameof(EscalationType.NearingBreach),
                breachType,
                ticket.AssignedAgentId,
                teamLeadUserId.Value,
                deadline,
                correlationId),
            cancellationToken);

        return true;
    }

    public async Task<bool> EvaluateBreachAsync(
        Guid ticketId,
        int expectedWorkflowVersion,
        string breachType,
        Guid correlationId,
        CancellationToken cancellationToken)
    {
        var ticket = await LoadTicketWithSlaAsync(ticketId, cancellationToken);
        if (ticket?.SlaInstance is null || !IsWorkflowActiveAndCurrent(ticket, expectedWorkflowVersion, breachType))
        {
            return false;
        }

        var now = _timeProvider.GetUtcNow();
        var deadline = GetDeadline(ticket.SlaInstance, breachType);
        if (now < deadline)
        {
            return false;
        }

        if (string.Equals(breachType, "FirstResponse", StringComparison.OrdinalIgnoreCase))
        {
            ticket.SlaInstance.IsResponseBreached = true;
        }
        else
        {
            ticket.SlaInstance.IsResolutionBreached = true;
        }

        var marker = $"[v{expectedWorkflowVersion}:{breachType}]";
        var alreadyEscalated = await _dbContext.TicketEscalations
            .AsNoTracking()
            .AnyAsync(e =>
                e.TicketId == ticket.Id &&
                e.EscalationType == EscalationType.Breached &&
                e.Reason.Contains(marker),
                cancellationToken);

        if (alreadyEscalated)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return false;
        }

        var teamLeadUserId = await ResolveTeamLeadUserIdAsync(ticket, cancellationToken);
        if (teamLeadUserId is null)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return false;
        }

        var reason = $"{breachType} SLA breached (deadline {deadline:u}) {marker}";
        _dbContext.TicketEscalations.Add(new TicketEscalation
        {
            Id = Guid.NewGuid(),
            TicketId = ticket.Id,
            TeamLeadUserId = teamLeadUserId.Value,
            EscalationType = EscalationType.Breached,
            Reason = reason,
            CreatedAtUtc = now
        });

        var evt = new SlaBreachedEvent(
            Guid.NewGuid(),
            1,
            correlationId,
            null,
            ticket.Id,
            ticket.TicketNumber,
            ticket.AssignedAgentId,
            teamLeadUserId.Value,
            deadline,
            breachType,
            expectedWorkflowVersion,
            now);

        var payloadJson = JsonSerializer.Serialize(evt);
        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = nameof(SlaBreachedEvent),
            ActorUserId = null,
            PayloadJson = payloadJson,
            CreatedAtUtc = now
        });

        _dbContext.OutboxMessages.Add(new OutboxMessage
        {
            EventId = evt.EventId,
            SchemaVersion = evt.SchemaVersion,
            CorrelationId = evt.CorrelationId,
            CausationId = evt.CausationId,
            EventType = nameof(SlaBreachedEvent),
            PayloadJson = payloadJson,
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        await _notificationSender.SendEscalationNotificationAsync(
            new EscalationNotification(
                ticket.Id,
                ticket.TicketNumber,
                nameof(EscalationType.Breached),
                breachType,
                ticket.AssignedAgentId,
                teamLeadUserId.Value,
                deadline,
                correlationId),
            cancellationToken);

        return true;
    }

    public async Task<int> EvaluatePendingSlasAsync(CancellationToken cancellationToken)
    {
        var active = await _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.Status != TicketStatus.Resolved
                && t.Status != TicketStatus.Closed
                && t.SlaInstance != null
                && t.SlaInstance.PausedAtUtc == null)
            .Select(t => new
            {
                t.Id,
                t.SlaInstance!.WorkflowVersion,
                HasFirstResponse = t.SlaInstance.FirstRespondedAtUtc != null
            })
            .ToListAsync(cancellationToken);

        var emitted = 0;
        var correlationId = Guid.NewGuid();

        foreach (var item in active)
        {
            if (!item.HasFirstResponse)
            {
                if (await EvaluateBreachAsync(item.Id, item.WorkflowVersion, "FirstResponse", correlationId, cancellationToken))
                    emitted++;
                else if (await EvaluateNearingBreachAsync(item.Id, item.WorkflowVersion, "FirstResponse", correlationId, cancellationToken))
                    emitted++;
            }

            if (await EvaluateBreachAsync(item.Id, item.WorkflowVersion, "Resolution", correlationId, cancellationToken))
                emitted++;
            else if (await EvaluateNearingBreachAsync(item.Id, item.WorkflowVersion, "Resolution", correlationId, cancellationToken))
                emitted++;
        }

        return emitted;
    }

    public async Task<IReadOnlyList<TicketEscalationDto>> GetEscalationsAsync(
        Guid teamLeadUserId,
        bool unacknowledgedOnly,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.TicketEscalations
            .AsNoTracking()
            .Where(e => e.TeamLeadUserId == teamLeadUserId);

        if (unacknowledgedOnly)
        {
            query = query.Where(e => e.AcknowledgedAtUtc == null);
        }

        return await query
            .OrderByDescending(e => e.CreatedAtUtc)
            .Select(e => new TicketEscalationDto(
                e.Id,
                e.TicketId,
                e.Ticket!.TicketNumber,
                e.Ticket.Subject,
                e.Ticket.Status.ToString(),
                e.TeamLeadUserId,
                e.EscalationType.ToString(),
                e.Reason,
                e.CreatedAtUtc,
                e.AcknowledgedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<TicketEscalationDto> AcknowledgeEscalationAsync(
        Guid teamLeadUserId,
        Guid escalationId,
        CancellationToken cancellationToken)
    {
        var escalation = await _dbContext.TicketEscalations
            .Include(e => e.Ticket)
            .FirstOrDefaultAsync(e => e.Id == escalationId, cancellationToken)
            ?? throw new NotFoundException("Escalation was not found.");

        if (escalation.TeamLeadUserId != teamLeadUserId)
        {
            throw new ForbiddenAppException("You can only acknowledge escalations assigned to you.");
        }

        if (!escalation.AcknowledgedAtUtc.HasValue)
        {
            escalation.AcknowledgedAtUtc = _timeProvider.GetUtcNow();
            _dbContext.AuditLogs.Add(new AuditLog
            {
                AggregateId = escalation.TicketId,
                EventType = "EscalationAcknowledged",
                ActorUserId = teamLeadUserId,
                PayloadJson = JsonSerializer.Serialize(new { escalationId = escalation.Id }),
                CreatedAtUtc = escalation.AcknowledgedAtUtc.Value
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return new TicketEscalationDto(
            escalation.Id,
            escalation.TicketId,
            escalation.Ticket?.TicketNumber ?? string.Empty,
            escalation.Ticket?.Subject ?? string.Empty,
            escalation.Ticket?.Status.ToString() ?? string.Empty,
            escalation.TeamLeadUserId,
            escalation.EscalationType.ToString(),
            escalation.Reason,
            escalation.CreatedAtUtc,
            escalation.AcknowledgedAtUtc);
    }

    private Task<Ticket?> LoadTicketWithSlaAsync(Guid ticketId, CancellationToken cancellationToken)
    {
        return _dbContext.Tickets
            .Include(t => t.SlaInstance)
            .Include(t => t.AssignedAgent)
            .ThenInclude(a => a!.Team)
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken);
    }

    private static bool IsWorkflowActiveAndCurrent(Ticket ticket, int expectedWorkflowVersion, string breachType)
    {
        if (ticket.Status is TicketStatus.Resolved or TicketStatus.Closed)
        {
            return false;
        }

        var sla = ticket.SlaInstance;
        if (sla is null || sla.WorkflowVersion != expectedWorkflowVersion || sla.PausedAtUtc.HasValue)
        {
            return false;
        }

        if (string.Equals(breachType, "FirstResponse", StringComparison.OrdinalIgnoreCase)
            && sla.FirstRespondedAtUtc.HasValue)
        {
            return false;
        }

        if (string.Equals(breachType, "Resolution", StringComparison.OrdinalIgnoreCase)
            && sla.ResolvedAtUtc.HasValue)
        {
            return false;
        }

        return true;
    }

    private static DateTimeOffset GetDeadline(TicketSlaInstance sla, string breachType) =>
        string.Equals(breachType, "FirstResponse", StringComparison.OrdinalIgnoreCase)
            ? sla.ResponseDueAtUtc
            : sla.ResolutionDueAtUtc;

    private async Task<Guid?> ResolveTeamLeadUserIdAsync(Ticket ticket, CancellationToken cancellationToken)
    {
        if (ticket.AssignedAgent?.Team is not null)
        {
            return ticket.AssignedAgent.Team.TeamLeadUserId;
        }

        return await _dbContext.Teams
            .AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.CreatedAtUtc)
            .Select(t => (Guid?)t.TeamLeadUserId)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
