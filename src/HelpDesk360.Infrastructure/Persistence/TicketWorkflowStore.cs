using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using HelpDesk360.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HelpDesk360.Infrastructure.Persistence;

public sealed class TicketWorkflowStore : ITicketWorkflowStore
{
    private static readonly SemaphoreSlim NonRelationalAssignmentLock = new(1, 1);
    private static long _fallbackTicketSequence;

    private static readonly TicketStatus[] ActiveTicketStatuses =
    [
        TicketStatus.Open,
        TicketStatus.Assigned,
        TicketStatus.InProgress,
        TicketStatus.WaitingForCustomer,
        TicketStatus.Reopened
    ];

    private readonly AppDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public TicketWorkflowStore(AppDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<TicketDetailDto> CreateTicketAsync(
        Guid actorUserId,
        CreateTicketRequest request,
        CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.UserId == actorUserId, cancellationToken)
            ?? throw new ForbiddenAppException("Only registered customers can submit tickets.");

        var priority = await _dbContext.Priorities
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PriorityId && p.IsActive, cancellationToken)
            ?? throw new NotFoundException("Selected priority does not exist or is inactive.");

        var policy = await _dbContext.SlaPolicies
            .AsNoTracking()
            .Where(s => s.PriorityId == priority.Id && s.IsActive)
            .OrderByDescending(s => s.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new ConflictException($"No active SLA policy is configured for priority '{priority.Name}'.");

        var isRelational = _dbContext.Database.IsRelational();
        if (!isRelational)
        {
            await NonRelationalAssignmentLock.WaitAsync(cancellationToken);
        }

        await using IDbContextTransaction? transaction = isRelational
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            var now = _timeProvider.GetUtcNow();
            var ticketNumber = await NextTicketNumberAsync(now, cancellationToken);
            var channel = Enum.Parse<TicketChannel>(request.Channel, ignoreCase: true);

            var ticket = new Ticket
            {
                Id = Guid.NewGuid(),
                TicketNumber = ticketNumber,
                CustomerId = customer.Id,
                PriorityId = priority.Id,
                Category = request.Category.Trim(),
                Subject = request.Subject.Trim(),
                Description = request.Description.Trim(),
                Status = TicketStatus.Open,
                Channel = channel,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            var (responseDueAtUtc, resolutionDueAtUtc) = SlaDeadlineCalculator.CalculateDeadlines(
                now,
                policy.FirstResponseMinutes,
                policy.ResolutionMinutes);

            var policySnapshot = JsonSerializer.Serialize(new
            {
                policyId = policy.Id,
                priorityId = priority.Id,
                priorityName = priority.Name,
                firstResponseMinutes = policy.FirstResponseMinutes,
                resolutionMinutes = policy.ResolutionMinutes,
                warningThresholdMinutes = policy.WarningThresholdMinutes
            });

            var slaInstance = new TicketSlaInstance
            {
                Id = Guid.NewGuid(),
                TicketId = ticket.Id,
                PolicySnapshotJson = policySnapshot,
                ResponseDueAtUtc = responseDueAtUtc,
                ResolutionDueAtUtc = resolutionDueAtUtc,
                WorkflowVersion = 1
            };

            _dbContext.Tickets.Add(ticket);
            _dbContext.TicketSlaInstances.Add(slaInstance);

            await AssignViaRoundRobinAsync(ticket, actorUserId, now, isRelational, cancellationToken);

            var createdPayload = JsonSerializer.Serialize(new
            {
                ticketId = ticket.Id,
                ticketNumber = ticket.TicketNumber,
                customerId = ticket.CustomerId,
                priorityId = ticket.PriorityId,
                assignedAgentId = ticket.AssignedAgentId,
                responseDueAtUtc,
                resolutionDueAtUtc
            });

            _dbContext.AuditLogs.Add(new AuditLog
            {
                AggregateId = ticket.Id,
                EventType = "TicketCreated",
                ActorUserId = actorUserId,
                PayloadJson = createdPayload,
                CreatedAtUtc = now
            });

            _dbContext.OutboxMessages.Add(new OutboxMessage
            {
                EventType = "TicketCreated",
                PayloadJson = createdPayload,
                CreatedAtUtc = now
            });

            await _dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return await LoadTicketDetailRequiredAsync(ticket.Id, cancellationToken);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
        finally
        {
            if (!isRelational)
            {
                NonRelationalAssignmentLock.Release();
            }
        }
    }

    public async Task<PagedResult<TicketSummaryDto>> GetCustomerTicketsAsync(
        Guid actorUserId,
        TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var customerId = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.UserId == actorUserId)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new ForbiddenAppException("Customer profile was not found for this account.");

        var query = _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.CustomerId == customerId);

        return await ExecutePagedSummaryQueryAsync(query, filter, cancellationToken);
    }

    public async Task<PagedResult<TicketSummaryDto>> GetAgentAssignedTicketsAsync(
        Guid actorUserId,
        TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var agentId = await _dbContext.Agents
            .AsNoTracking()
            .Where(a => a.UserId == actorUserId)
            .Select(a => (Guid?)a.Id)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new ForbiddenAppException("Agent profile was not found for this account.");

        var query = _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.AssignedAgentId == agentId);

        return await ExecutePagedSummaryQueryAsync(query, filter, cancellationToken);
    }

    public async Task<PagedResult<TicketSummaryDto>> GetStaffTicketsAsync(
        Guid actorUserId,
        bool isTeamLead,
        TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.Tickets.AsNoTracking();

        if (isTeamLead)
        {
            var leadTeamIds = await _dbContext.Teams
                .AsNoTracking()
                .Where(t => t.TeamLeadUserId == actorUserId && t.IsActive)
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);

            query = query.Where(t =>
                t.AssignedAgentId == null ||
                (t.AssignedAgent != null && leadTeamIds.Contains(t.AssignedAgent.TeamId)));
        }
        else
        {
            var agent = await _dbContext.Agents
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.UserId == actorUserId, cancellationToken)
                ?? throw new ForbiddenAppException("Agent profile was not found for this account.");

            query = query.Where(t =>
                t.AssignedAgentId == agent.Id ||
                (t.AssignedAgent != null && t.AssignedAgent.TeamId == agent.TeamId));
        }

        return await ExecutePagedSummaryQueryAsync(query, filter, cancellationToken);
    }

    public async Task<(TicketAuthorizationContext Context, Guid? ActorAgentTeamId, bool ActorLeadsAnyTeam)?> GetTicketWithAuthContextAsync(
        Guid ticketId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var ticketMeta = await _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.Id == ticketId)
            .Select(t => new
            {
                CustomerUserId = t.Customer!.UserId,
                AssignedAgentUserId = t.AssignedAgent != null ? (Guid?)t.AssignedAgent.UserId : null,
                AssignedTeamId = t.AssignedAgent != null ? (Guid?)t.AssignedAgent.TeamId : null,
                AssignedTeamLeadUserId = t.AssignedAgent != null ? (Guid?)t.AssignedAgent.Team!.TeamLeadUserId : null
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (ticketMeta is null)
        {
            return null;
        }

        var detail = await LoadTicketDetailRequiredAsync(ticketId, cancellationToken);

        var actorAgentTeamId = await _dbContext.Agents
            .AsNoTracking()
            .Where(a => a.UserId == actorUserId)
            .Select(a => (Guid?)a.TeamId)
            .FirstOrDefaultAsync(cancellationToken);

        var actorLeadsAnyTeam = await _dbContext.Teams
            .AsNoTracking()
            .AnyAsync(t => t.TeamLeadUserId == actorUserId && t.IsActive, cancellationToken);

        var authContext = new TicketAuthorizationContext(
            detail,
            ticketMeta.CustomerUserId,
            ticketMeta.AssignedAgentUserId,
            ticketMeta.AssignedTeamId,
            ticketMeta.AssignedTeamLeadUserId);

        return (authContext, actorAgentTeamId, actorLeadsAnyTeam);
    }

    public async Task<TicketDetailDto> AssignTicketAsync(
        Guid actorUserId,
        Guid ticketId,
        AssignTicketRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = await _dbContext.Tickets
            .Include(t => t.AssignedAgent)
            .ThenInclude(a => a!.Team)
            .FirstOrDefaultAsync(t => t.Id == ticketId, cancellationToken)
            ?? throw new NotFoundException("Ticket was not found.");

        var targetAgent = await _dbContext.Agents
            .Include(a => a.Team)
            .FirstOrDefaultAsync(a => a.Id == request.AgentId, cancellationToken)
            ?? throw new NotFoundException("Target agent was not found.");

        if (targetAgent.Team is null || !targetAgent.Team.IsActive || targetAgent.Team.TeamLeadUserId != actorUserId)
        {
            throw new ForbiddenAppException("You can only assign tickets to agents in teams you lead.");
        }

        if (ticket.AssignedAgent?.Team is not null && ticket.AssignedAgent.Team.TeamLeadUserId != actorUserId)
        {
            throw new ForbiddenAppException("You cannot reassign a ticket belonging to another team lead.");
        }

        var targetUserActive = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == targetAgent.UserId)
            .Select(u => u.IsActive)
            .FirstOrDefaultAsync(cancellationToken);

        if (!targetUserActive)
        {
            throw new ConflictException("Target agent account is inactive.");
        }

        var now = _timeProvider.GetUtcNow();

        var openAssignments = await _dbContext.TicketAssignments
            .Where(a => a.TicketId == ticket.Id && a.UnassignedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var existing in openAssignments)
        {
            existing.UnassignedAtUtc = now;
        }

        ticket.AssignedAgentId = targetAgent.Id;
        if (ticket.Status == TicketStatus.Open)
        {
            ticket.Status = TicketStatus.Assigned;
        }
        ticket.UpdatedAtUtc = now;

        _dbContext.TicketAssignments.Add(new TicketAssignment
        {
            Id = Guid.NewGuid(),
            TicketId = ticket.Id,
            AgentId = targetAgent.Id,
            AssignedByUserId = actorUserId,
            Reason = request.Reason.Trim(),
            AssignedAtUtc = now
        });

        var payload = JsonSerializer.Serialize(new
        {
            ticketId = ticket.Id,
            agentId = targetAgent.Id,
            assignedByUserId = actorUserId,
            reason = request.Reason.Trim()
        });

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = "TicketAssigned",
            ActorUserId = actorUserId,
            PayloadJson = payload,
            CreatedAtUtc = now
        });

        _dbContext.OutboxMessages.Add(new OutboxMessage
        {
            EventType = "TicketAssigned",
            PayloadJson = payload,
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return await LoadTicketDetailRequiredAsync(ticket.Id, cancellationToken);
    }

    private async Task AssignViaRoundRobinAsync(
        Ticket ticket,
        Guid actorUserId,
        DateTimeOffset now,
        bool isRelational,
        CancellationToken cancellationToken)
    {
        var activeTeams = await _dbContext.Teams
            .OrderBy(t => t.CreatedAtUtc)
            .ThenBy(t => t.Id)
            .Where(t => t.IsActive)
            .ToListAsync(cancellationToken);

        if (activeTeams.Count == 0)
        {
            _dbContext.AuditLogs.Add(new AuditLog
            {
                AggregateId = ticket.Id,
                EventType = "TicketUnassignedNoActiveTeam",
                ActorUserId = actorUserId,
                PayloadJson = JsonSerializer.Serialize(new { ticketNumber = ticket.TicketNumber }),
                CreatedAtUtc = now
            });
            return;
        }

        foreach (var team in activeTeams)
        {
            var assignmentState = await LockOrEnsureAssignmentStateAsync(team.Id, now, isRelational, cancellationToken);

            var activeUsers = _dbContext.Users.AsNoTracking().Where(u => u.IsActive);
            var availableAgents = await _dbContext.Agents
                .AsNoTracking()
                .Where(a => a.TeamId == team.Id && a.IsAvailable)
                .Join(activeUsers, a => a.UserId, u => u.Id, (a, _) => a)
                .OrderBy(a => a.CreatedAtUtc)
                .ThenBy(a => a.Id)
                .ToListAsync(cancellationToken);

            if (availableAgents.Count == 0)
            {
                continue;
            }

            var agentIds = availableAgents.Select(a => a.Id).ToList();
            var workloadCounts = await _dbContext.Tickets
                .AsNoTracking()
                .Where(t => t.AssignedAgentId != null
                    && agentIds.Contains(t.AssignedAgentId.Value)
                    && ActiveTicketStatuses.Contains(t.Status))
                .GroupBy(t => t.AssignedAgentId!.Value)
                .Select(g => new { AgentId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.AgentId, x => x.Count, cancellationToken);

            var candidates = availableAgents
                .Select(a => new RoundRobinSelector.Candidate(
                    a.Id,
                    workloadCounts.GetValueOrDefault(a.Id, 0),
                    a.MaxConcurrentTickets))
                .ToList();

            var selectedAgentId = RoundRobinSelector.SelectNextAgent(candidates, assignmentState.LastAssignedAgentId);
            if (selectedAgentId is null)
            {
                continue;
            }

            ticket.AssignedAgentId = selectedAgentId.Value;
            ticket.Status = TicketStatus.Assigned;
            assignmentState.LastAssignedAgentId = selectedAgentId.Value;
            assignmentState.UpdatedAtUtc = now;

            _dbContext.TicketAssignments.Add(new TicketAssignment
            {
                Id = Guid.NewGuid(),
                TicketId = ticket.Id,
                AgentId = selectedAgentId.Value,
                AssignedByUserId = null,
                Reason = "Auto-assigned via round-robin",
                AssignedAtUtc = now
            });

            var assignPayload = JsonSerializer.Serialize(new
            {
                ticketId = ticket.Id,
                agentId = selectedAgentId.Value,
                teamId = team.Id,
                reason = "Auto-assigned via round-robin"
            });

            _dbContext.AuditLogs.Add(new AuditLog
            {
                AggregateId = ticket.Id,
                EventType = "TicketAssigned",
                ActorUserId = null,
                PayloadJson = assignPayload,
                CreatedAtUtc = now
            });

            _dbContext.OutboxMessages.Add(new OutboxMessage
            {
                EventType = "TicketAssigned",
                PayloadJson = assignPayload,
                CreatedAtUtc = now
            });

            return;
        }

        // Fallback when no eligible agent is available in any active team
        var primaryTeam = activeTeams[0];
        _dbContext.TicketEscalations.Add(new TicketEscalation
        {
            Id = Guid.NewGuid(),
            TicketId = ticket.Id,
            TeamLeadUserId = primaryTeam.TeamLeadUserId,
            EscalationType = EscalationType.Manual,
            Reason = "No available agent within capacity at ticket creation; routed to unassigned queue.",
            CreatedAtUtc = now
        });

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = "TicketUnassignedNoEligibleAgent",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                ticketId = ticket.Id,
                notifiedTeamLeadUserId = primaryTeam.TeamLeadUserId
            }),
            CreatedAtUtc = now
        });
    }

    private async Task<AssignmentState> LockOrEnsureAssignmentStateAsync(
        Guid teamId,
        DateTimeOffset now,
        bool isRelational,
        CancellationToken cancellationToken)
    {
        if (isRelational)
        {
            var locked = await _dbContext.AssignmentStates
                .FromSqlInterpolated($"SELECT * FROM \"AssignmentStates\" WHERE \"TeamId\" = {teamId} FOR UPDATE")
                .FirstOrDefaultAsync(cancellationToken);

            if (locked is not null)
            {
                return locked;
            }
        }
        else
        {
            var existing = await _dbContext.AssignmentStates
                .FirstOrDefaultAsync(s => s.TeamId == teamId, cancellationToken);
            if (existing is not null)
            {
                return existing;
            }
        }

        var created = new AssignmentState
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            UpdatedAtUtc = now
        };
        _dbContext.AssignmentStates.Add(created);
        return created;
    }

    private async Task<string> NextTicketNumberAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        long sequenceValue;
        if (_dbContext.Database.IsNpgsql())
        {
            sequenceValue = await _dbContext.Database
                .SqlQueryRaw<long>("SELECT nextval('ticket_number_seq') AS \"Value\"")
                .SingleAsync(cancellationToken);
        }
        else
        {
            sequenceValue = Interlocked.Increment(ref _fallbackTicketSequence);
        }

        return $"HD-{now.UtcDateTime:yyyy}-{sequenceValue:D5}";
    }

    private async Task<PagedResult<TicketSummaryDto>> ExecutePagedSummaryQueryAsync(
        IQueryable<Ticket> query,
        TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(filter.Status)
            && Enum.TryParse<TicketStatus>(filter.Status, ignoreCase: true, out var statusFilter))
        {
            query = query.Where(t => t.Status == statusFilter);
        }

        if (filter.PriorityId.HasValue)
        {
            query = query.Where(t => t.PriorityId == filter.PriorityId.Value);
        }

        if (filter.AssignedAgentId.HasValue)
        {
            query = query.Where(t => t.AssignedAgentId == filter.AssignedAgentId.Value);
        }

        if (filter.UnassignedOnly)
        {
            query = query.Where(t => t.AssignedAgentId == null);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim().ToLowerInvariant();
            query = query.Where(t =>
                t.TicketNumber.ToLower().Contains(term) ||
                t.Subject.ToLower().Contains(term) ||
                t.Category.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var rawItems = await query
            .OrderByDescending(t => t.CreatedAtUtc)
            .ThenBy(t => t.Id)
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(t => new
            {
                t.Id,
                t.TicketNumber,
                t.Subject,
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
                ResponseDueAtUtc = t.SlaInstance != null ? (DateTimeOffset?)t.SlaInstance.ResponseDueAtUtc : null,
                ResolutionDueAtUtc = t.SlaInstance != null ? (DateTimeOffset?)t.SlaInstance.ResolutionDueAtUtc : null,
                IsResponseBreached = t.SlaInstance != null && t.SlaInstance.IsResponseBreached,
                IsResolutionBreached = t.SlaInstance != null && t.SlaInstance.IsResolutionBreached
            })
            .ToListAsync(cancellationToken);

        var userIds = rawItems
            .SelectMany(x => x.AssignedAgentUserId.HasValue
                ? new[] { x.CustomerUserId, x.AssignedAgentUserId.Value }
                : [x.CustomerUserId])
            .Distinct()
            .ToList();

        var userNames = await _dbContext.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        var items = rawItems
            .Select(x => new TicketSummaryDto(
                x.Id,
                x.TicketNumber,
                x.Subject,
                x.Category,
                x.Status.ToString(),
                x.Channel.ToString(),
                x.PriorityId,
                x.PriorityName,
                x.CustomerId,
                userNames.GetValueOrDefault(x.CustomerUserId, "Customer"),
                x.AssignedAgentId,
                x.AssignedAgentUserId.HasValue
                    ? userNames.GetValueOrDefault(x.AssignedAgentUserId.Value, "Agent")
                    : null,
                x.CreatedAtUtc,
                x.UpdatedAtUtc,
                x.ResponseDueAtUtc,
                x.ResolutionDueAtUtc,
                x.IsResponseBreached,
                x.IsResolutionBreached))
            .ToList();

        return new PagedResult<TicketSummaryDto>(items, filter.Page, filter.PageSize, totalCount);
    }

    private async Task<TicketDetailDto> LoadTicketDetailRequiredAsync(Guid ticketId, CancellationToken cancellationToken)
    {
        var raw = await _dbContext.Tickets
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

        var userNames = await _dbContext.Users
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
            history);
    }

    private static int ExtractWarningMinutes(string policySnapshotJson)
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
