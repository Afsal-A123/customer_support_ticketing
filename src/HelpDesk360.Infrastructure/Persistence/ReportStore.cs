using HelpDesk360.Application.Abstractions;
using HelpDesk360.Contracts.Reports;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.Infrastructure.Persistence;

public sealed class ReportStore : IReportStore
{
    private readonly AppDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public ReportStore(AppDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<DashboardReportDto> GetDashboardAsync(
        Guid teamLeadUserId,
        ReportFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var rows = await LoadScopedTicketsAsync(teamLeadUserId, filter, cancellationToken);

        var totalTickets = rows.Count;
        var openTickets = rows.Count(r => r.Status is not TicketStatus.Resolved and not TicketStatus.Closed);
        var unassignedTickets = rows.Count(r => r.AssignedAgentId == null && r.Status is not TicketStatus.Resolved and not TicketStatus.Closed);

        var breachedTickets = rows.Count(r => IsEffectiveResponseBreached(r, now) || IsEffectiveResolutionBreached(r, now));
        var atRiskTickets = rows.Count(r => TryGetAtRisk(r, now) is not null);

        var responseEvaluated = rows.Where(r => r.Sla is not null && (r.Sla.FirstRespondedAtUtc.HasValue || IsEffectiveResponseBreached(r, now))).ToList();
        var responseCompliant = responseEvaluated.Count(r => !IsEffectiveResponseBreached(r, now));
        var firstResponseComplianceRate = responseEvaluated.Count == 0
            ? 100.0
            : Math.Round(100.0 * responseCompliant / responseEvaluated.Count, 1);

        var resolutionEvaluated = rows.Where(r => r.Sla is not null && (r.Sla.ResolvedAtUtc.HasValue || IsEffectiveResolutionBreached(r, now))).ToList();
        var resolutionCompliant = resolutionEvaluated.Count(r => !IsEffectiveResolutionBreached(r, now));
        var resolutionComplianceRate = resolutionEvaluated.Count == 0
            ? 100.0
            : Math.Round(100.0 * resolutionCompliant / resolutionEvaluated.Count, 1);

        var respondedDurations = rows
            .Where(r => r.Sla?.FirstRespondedAtUtc != null)
            .Select(r => (r.Sla!.FirstRespondedAtUtc!.Value - r.CreatedAtUtc).TotalMinutes)
            .ToList();
        var avgFirstResponse = respondedDurations.Count == 0 ? 0.0 : Math.Round(respondedDurations.Average(), 1);

        var resolvedDurations = rows
            .Where(r => r.ResolvedAtUtc != null)
            .Select(r => (r.ResolvedAtUtc!.Value - r.CreatedAtUtc).TotalMinutes)
            .ToList();
        var avgResolution = resolvedDurations.Count == 0 ? 0.0 : Math.Round(resolvedDurations.Average(), 1);

        var byStatus = rows
            .GroupBy(r => r.Status.ToString())
            .Select(g => new CountByLabelDto(g.Key, g.Count()))
            .OrderBy(x => x.Label)
            .ToList();

        var byPriority = rows
            .GroupBy(r => new { r.PriorityName, r.PrioritySortOrder })
            .OrderBy(g => g.Key.PrioritySortOrder)
            .Select(g => new CountByLabelDto(g.Key.PriorityName, g.Count()))
            .ToList();

        return new DashboardReportDto(
            totalTickets,
            openTickets,
            unassignedTickets,
            atRiskTickets,
            breachedTickets,
            firstResponseComplianceRate,
            resolutionComplianceRate,
            avgFirstResponse,
            avgResolution,
            byStatus,
            byPriority);
    }

    public async Task<IReadOnlyList<SlaBreachItemDto>> GetBreachesAsync(
        Guid teamLeadUserId,
        ReportFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var rows = await LoadScopedTicketsAsync(teamLeadUserId, filter, cancellationToken);

        return rows
            .Where(r => r.Sla is not null && (IsEffectiveResponseBreached(r, now) || IsEffectiveResolutionBreached(r, now)))
            .OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new SlaBreachItemDto(
                r.Id,
                r.TicketNumber,
                r.Subject,
                r.PriorityName,
                r.Status.ToString(),
                r.AssignedAgentName,
                r.Sla!.ResponseDueAtUtc,
                r.Sla.ResolutionDueAtUtc,
                IsEffectiveResponseBreached(r, now),
                IsEffectiveResolutionBreached(r, now),
                r.CreatedAtUtc))
            .ToList();
    }

    public async Task<IReadOnlyList<AtRiskTicketDto>> GetAtRiskAsync(
        Guid teamLeadUserId,
        ReportFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var rows = await LoadScopedTicketsAsync(teamLeadUserId, filter, cancellationToken);

        return rows
            .Select(r => new { Row = r, Risk = TryGetAtRisk(r, now) })
            .Where(x => x.Risk is not null)
            .OrderBy(x => x.Risk!.Value.MinutesRemaining)
            .Select(x => new AtRiskTicketDto(
                x.Row.Id,
                x.Row.TicketNumber,
                x.Row.Subject,
                x.Row.PriorityName,
                x.Row.Status.ToString(),
                x.Row.AssignedAgentName,
                x.Risk!.Value.RiskType,
                x.Risk!.Value.DeadlineUtc,
                x.Risk!.Value.MinutesRemaining))
            .ToList();
    }

    public async Task<IReadOnlyList<AgentPerformanceDto>> GetAgentPerformanceAsync(
        Guid teamLeadUserId,
        ReportFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var leadTeamIds = await _dbContext.Teams
            .AsNoTracking()
            .Where(t => t.TeamLeadUserId == teamLeadUserId && t.IsActive)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

        var agentsQuery = _dbContext.Agents
            .AsNoTracking()
            .Include(a => a.Team)
            .Where(a => leadTeamIds.Contains(a.TeamId));

        if (filter.TeamId.HasValue)
        {
            agentsQuery = agentsQuery.Where(a => a.TeamId == filter.TeamId.Value);
        }

        if (filter.AgentId.HasValue)
        {
            agentsQuery = agentsQuery.Where(a => a.Id == filter.AgentId.Value);
        }

        var agents = await agentsQuery.OrderBy(a => a.CreatedAtUtc).ToListAsync(cancellationToken);
        var userIds = agents.Select(a => a.UserId).ToList();
        var userNames = await _dbContext.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        var rows = await LoadScopedTicketsAsync(teamLeadUserId, filter, cancellationToken);

        return agents.Select(agent =>
        {
            var agentTickets = rows.Where(r => r.AssignedAgentId == agent.Id).ToList();
            var active = agentTickets.Count(r => r.Status is not TicketStatus.Resolved and not TicketStatus.Closed);
            var resolved = agentTickets.Count(r => r.Status is TicketStatus.Resolved or TicketStatus.Closed);
            var breached = agentTickets.Count(r => IsEffectiveResponseBreached(r, now) || IsEffectiveResolutionBreached(r, now));

            var respDurations = agentTickets
                .Where(r => r.Sla?.FirstRespondedAtUtc != null)
                .Select(r => (r.Sla!.FirstRespondedAtUtc!.Value - r.CreatedAtUtc).TotalMinutes)
                .ToList();
            var resDurations = agentTickets
                .Where(r => r.ResolvedAtUtc != null)
                .Select(r => (r.ResolvedAtUtc!.Value - r.CreatedAtUtc).TotalMinutes)
                .ToList();

            return new AgentPerformanceDto(
                agent.Id,
                userNames.GetValueOrDefault(agent.UserId, "Agent"),
                agent.Team?.Name ?? string.Empty,
                agent.IsAvailable,
                agentTickets.Count,
                active,
                resolved,
                breached,
                respDurations.Count == 0 ? 0.0 : Math.Round(respDurations.Average(), 1),
                resDurations.Count == 0 ? 0.0 : Math.Round(resDurations.Average(), 1));
        }).ToList();
    }

    private async Task<List<ReportTicketRow>> LoadScopedTicketsAsync(
        Guid teamLeadUserId,
        ReportFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var leadTeamIds = await _dbContext.Teams
            .AsNoTracking()
            .Where(t => t.TeamLeadUserId == teamLeadUserId && t.IsActive)
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

        var query = _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.AssignedAgentId == null || (t.AssignedAgent != null && leadTeamIds.Contains(t.AssignedAgent.TeamId)));

        if (filter.FromUtc.HasValue)
        {
            query = query.Where(t => t.CreatedAtUtc >= filter.FromUtc.Value);
        }

        if (filter.ToUtc.HasValue)
        {
            query = query.Where(t => t.CreatedAtUtc <= filter.ToUtc.Value);
        }

        if (filter.TeamId.HasValue)
        {
            query = query.Where(t => t.AssignedAgent != null && t.AssignedAgent.TeamId == filter.TeamId.Value);
        }

        if (filter.AgentId.HasValue)
        {
            query = query.Where(t => t.AssignedAgentId == filter.AgentId.Value);
        }

        if (filter.PriorityId.HasValue)
        {
            query = query.Where(t => t.PriorityId == filter.PriorityId.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Status)
            && Enum.TryParse<TicketStatus>(filter.Status, ignoreCase: true, out var statusFilter))
        {
            query = query.Where(t => t.Status == statusFilter);
        }

        var raw = await query
            .Select(t => new
            {
                t.Id,
                t.TicketNumber,
                t.Subject,
                t.Status,
                PriorityName = t.Priority!.Name,
                PrioritySortOrder = t.Priority.SortOrder,
                t.AssignedAgentId,
                AssignedAgentUserId = t.AssignedAgent != null ? (Guid?)t.AssignedAgent.UserId : null,
                t.CreatedAtUtc,
                t.ResolvedAtUtc,
                Sla = t.SlaInstance
            })
            .ToListAsync(cancellationToken);

        var agentUserIds = raw
            .Where(x => x.AssignedAgentUserId.HasValue)
            .Select(x => x.AssignedAgentUserId!.Value)
            .Distinct()
            .ToList();

        var agentNames = agentUserIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _dbContext.Users
                .AsNoTracking()
                .Where(u => agentUserIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        return raw.Select(x => new ReportTicketRow(
            x.Id,
            x.TicketNumber,
            x.Subject,
            x.Status,
            x.PriorityName,
            x.PrioritySortOrder,
            x.AssignedAgentId,
            x.AssignedAgentUserId.HasValue ? agentNames.GetValueOrDefault(x.AssignedAgentUserId.Value, "Agent") : null,
            x.CreatedAtUtc,
            x.ResolvedAtUtc,
            x.Sla,
            x.Sla is null ? 0 : TicketDetailQueryHelper.ExtractWarningMinutes(x.Sla.PolicySnapshotJson)))
            .ToList();
    }

    private static bool IsEffectiveResponseBreached(ReportTicketRow row, DateTimeOffset now)
    {
        if (row.Sla is null) return false;
        if (row.Sla.IsResponseBreached) return true;
        if (row.Sla.FirstRespondedAtUtc.HasValue || row.Sla.PausedAtUtc.HasValue) return false;
        if (row.Status is TicketStatus.Resolved or TicketStatus.Closed) return false;
        return now > row.Sla.ResponseDueAtUtc;
    }

    private static bool IsEffectiveResolutionBreached(ReportTicketRow row, DateTimeOffset now)
    {
        if (row.Sla is null) return false;
        if (row.Sla.IsResolutionBreached) return true;
        if (row.Sla.ResolvedAtUtc.HasValue || row.Sla.PausedAtUtc.HasValue) return false;
        if (row.Status is TicketStatus.Resolved or TicketStatus.Closed) return false;
        return now > row.Sla.ResolutionDueAtUtc;
    }

    private static (string RiskType, DateTimeOffset DeadlineUtc, int MinutesRemaining)? TryGetAtRisk(
        ReportTicketRow row,
        DateTimeOffset now)
    {
        if (row.Sla is null || row.Sla.PausedAtUtc.HasValue || row.Status is TicketStatus.Resolved or TicketStatus.Closed)
        {
            return null;
        }

        if (IsEffectiveResponseBreached(row, now) || IsEffectiveResolutionBreached(row, now))
        {
            return null;
        }

        var warningMinutes = row.WarningThresholdMinutes;
        if (!row.Sla.FirstRespondedAtUtc.HasValue)
        {
            var respRemaining = (int)Math.Floor((row.Sla.ResponseDueAtUtc - now).TotalMinutes);
            if (respRemaining >= 0 && respRemaining <= warningMinutes)
            {
                return ("FirstResponse", row.Sla.ResponseDueAtUtc, respRemaining);
            }
        }

        var resRemaining = (int)Math.Floor((row.Sla.ResolutionDueAtUtc - now).TotalMinutes);
        if (resRemaining >= 0 && resRemaining <= warningMinutes)
        {
            return ("Resolution", row.Sla.ResolutionDueAtUtc, resRemaining);
        }

        return null;
    }

    private sealed record ReportTicketRow(
        Guid Id,
        string TicketNumber,
        string Subject,
        TicketStatus Status,
        string PriorityName,
        int PrioritySortOrder,
        Guid? AssignedAgentId,
        string? AssignedAgentName,
        DateTimeOffset CreatedAtUtc,
        DateTimeOffset? ResolvedAtUtc,
        TicketSlaInstance? Sla,
        int WarningThresholdMinutes);
}
