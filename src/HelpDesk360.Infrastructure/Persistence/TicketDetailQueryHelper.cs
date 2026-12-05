using System.Text.Json;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Contracts.Tickets;
using HelpDesk360.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.Infrastructure.Persistence;

internal static class TicketDetailQueryHelper
{
    public static async Task<Ticket> LoadAuthorizedTicketAsync(
        AppDbContext dbContext,
        Guid ticketId,
        Guid actorUserId,
        IReadOnlyList<string> roles,
        bool includeSla,
        CancellationToken cancellationToken)
    {
        IQueryable<Ticket> query = dbContext.Tickets
            .Include(t => t.Customer)
            .Include(t => t.AssignedAgent)
            .ThenInclude(a => a!.Team);

        if (includeSla)
        {
            query = query.Include(t => t.SlaInstance);
        }

        var ticket = await query.FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken)
            ?? throw new NotFoundException("Ticket was not found.");

        var actorAgentTeamId = await dbContext.Agents
            .AsNoTracking()
            .Where(a => a.UserId == actorUserId)
            .Select(a => (Guid?)a.TeamId)
            .FirstOrDefaultAsync(cancellationToken);

        var actorLeadsAnyTeam = await dbContext.Teams
            .AsNoTracking()
            .AnyAsync(t => t.TeamLeadUserId == actorUserId && t.IsActive, cancellationToken);

        TicketAuthorizationRules.EnsureCanView(
            actorUserId,
            roles,
            ticket.Customer!.UserId,
            ticket.AssignedAgentId,
            ticket.AssignedAgent?.UserId,
            ticket.AssignedAgent?.TeamId,
            ticket.AssignedAgent?.Team?.TeamLeadUserId,
            actorAgentTeamId,
            actorLeadsAnyTeam);

        return ticket;
    }

    public static async Task<TicketDetailDto> LoadDetailRequiredAsync(
        AppDbContext dbContext,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        var raw = await dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.Id == ticketId)
            .Select(t => new
            {
                t.Id,
                t.TicketNumber,
                t.Subject,
                t.Description,
                t.Category,
                t.Status,
                t.Channel,
                t.PriorityId,
                PriorityName = t.Priority!.Name,
                t.CustomerId,
                CustomerUserId = t.Customer!.UserId,
                t.AssignedAgentId,
                AssignedAgentUserId = t.AssignedAgent != null ? (Guid?)t.AssignedAgent.UserId : null,
                t.CreatedAtUtc,
                t.UpdatedAtUtc,
                t.ResolvedAtUtc,
                Sla = t.SlaInstance == null
                    ? null
                    : new
                    {
                        t.SlaInstance.PolicySnapshotJson,
                        t.SlaInstance.ResponseDueAtUtc,
                        t.SlaInstance.ResolutionDueAtUtc,
                        t.SlaInstance.FirstRespondedAtUtc,
                        t.SlaInstance.ResolvedAtUtc,
                        t.SlaInstance.IsResponseBreached,
                        t.SlaInstance.IsResolutionBreached
                    },
                Assignments = t.Assignments
                    .OrderBy(a => a.AssignedAtUtc)
                    .Select(a => new
                    {
                        a.Id,
                        a.AgentId,
                        AgentUserId = a.Agent!.UserId,
                        a.AssignedByUserId,
                        a.Reason,
                        a.AssignedAtUtc,
                        a.UnassignedAtUtc
                    })
                    .ToList(),
                Attachments = t.Attachments
                    .OrderBy(att => att.CreatedAtUtc)
                    .Select(att => new TicketAttachmentDto(
                        att.Id,
                        att.TicketId,
                        att.ReplyId,
                        att.FileName,
                        att.ContentType,
                        att.SizeBytes,
                        att.CreatedAtUtc))
                    .ToList()
            })
            .FirstAsync(cancellationToken);

        var userIds = new HashSet<Guid> { raw.CustomerUserId };
        if (raw.AssignedAgentUserId.HasValue)
        {
            userIds.Add(raw.AssignedAgentUserId.Value);
        }
        foreach (var a in raw.Assignments)
        {
            userIds.Add(a.AgentUserId);
        }

        var userNames = await dbContext.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        TicketSlaDto? slaDto = null;
        if (raw.Sla is not null)
        {
            var warningMinutes = ExtractWarningMinutes(raw.Sla.PolicySnapshotJson);
            slaDto = new TicketSlaDto(
                raw.Sla.ResponseDueAtUtc,
                raw.Sla.ResolutionDueAtUtc,
                raw.Sla.FirstRespondedAtUtc,
                raw.Sla.ResolvedAtUtc,
                raw.Sla.IsResponseBreached,
                raw.Sla.IsResolutionBreached,
                warningMinutes);
        }

        var history = raw.Assignments
            .Select(a => new TicketAssignmentHistoryDto(
                a.Id,
                a.AgentId,
                userNames.GetValueOrDefault(a.AgentUserId, "Agent"),
                a.AssignedByUserId,
                a.Reason,
                a.AssignedAtUtc,
                a.UnassignedAtUtc))
            .ToList();

        return new TicketDetailDto(
            raw.Id,
            raw.TicketNumber,
            raw.Subject,
            raw.Description,
            raw.Category,
            raw.Status.ToString(),
            raw.Channel.ToString(),
            raw.PriorityId,
            raw.PriorityName,
            raw.CustomerId,
            userNames.GetValueOrDefault(raw.CustomerUserId, "Customer"),
            raw.AssignedAgentId,
            raw.AssignedAgentUserId.HasValue
                ? userNames.GetValueOrDefault(raw.AssignedAgentUserId.Value, "Agent")
                : null,
            raw.CreatedAtUtc,
            raw.UpdatedAtUtc,
            raw.ResolvedAtUtc,
            slaDto,
            history,
            raw.Attachments);
    }

    public static int ExtractWarningMinutes(string policySnapshotJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(policySnapshotJson);
            if (doc.RootElement.TryGetProperty("warningThresholdMinutes", out var prop) && prop.TryGetInt32(out var minutes))
            {
                return minutes;
            }
        }
        catch
        {
            // Ignore malformed snapshot JSON
        }

        return 0;
    }
}
