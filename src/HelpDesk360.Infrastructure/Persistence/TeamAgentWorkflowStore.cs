using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Teams;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using HelpDesk360.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HelpDesk360.Infrastructure.Persistence;

public sealed class TeamAgentWorkflowStore : ITeamAgentWorkflowStore
{
    private static readonly TicketStatus[] ActiveTicketStatuses =
    [
        TicketStatus.Open,
        TicketStatus.Assigned,
        TicketStatus.InProgress,
        TicketStatus.WaitingForCustomer,
        TicketStatus.Reopened
    ];

    private readonly AppDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;
    private readonly TimeProvider _timeProvider;

    public TeamAgentWorkflowStore(
        AppDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole<Guid>> roleManager,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<TeamDto>> GetTeamsAsync(
        Guid actorUserId,
        bool isTeamLead,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.Teams.AsNoTracking().Where(t => t.IsActive);

        if (isTeamLead)
        {
            query = query.Where(t => t.TeamLeadUserId == actorUserId);
        }
        else
        {
            var agentTeamId = await _dbContext.Agents
                .AsNoTracking()
                .Where(a => a.UserId == actorUserId)
                .Select(a => (Guid?)a.TeamId)
                .FirstOrDefaultAsync(cancellationToken);

            query = agentTeamId.HasValue
                ? query.Where(t => t.Id == agentTeamId.Value)
                : query.Where(_ => false);
        }

        return await query
            .OrderBy(t => t.Name)
            .Select(t => new TeamDto(
                t.Id,
                t.Name,
                t.TeamLeadUserId,
                t.IsActive,
                t.Agents.Count,
                t.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<TeamDto> CreateTeamAsync(
        Guid teamLeadUserId,
        CreateTeamRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var exists = await _dbContext.Teams
            .AnyAsync(t => t.Name.ToLower() == name.ToLower(), cancellationToken);
        if (exists)
        {
            throw new ConflictException($"A team named '{name}' already exists.");
        }

        var now = _timeProvider.GetUtcNow();
        var team = new Team
        {
            Id = Guid.NewGuid(),
            Name = name,
            TeamLeadUserId = teamLeadUserId,
            IsActive = true,
            CreatedAtUtc = now
        };

        _dbContext.Teams.Add(team);
        _dbContext.AssignmentStates.Add(new AssignmentState
        {
            Id = Guid.NewGuid(),
            TeamId = team.Id,
            UpdatedAtUtc = now
        });
        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = team.Id,
            EventType = "TeamCreated",
            ActorUserId = teamLeadUserId,
            PayloadJson = JsonSerializer.Serialize(new { teamId = team.Id, name = team.Name }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return new TeamDto(team.Id, team.Name, team.TeamLeadUserId, team.IsActive, 0, team.CreatedAtUtc);
    }

    public async Task<IReadOnlyList<AgentDto>> GetTeamAgentsAsync(
        Guid actorUserId,
        bool isTeamLead,
        Guid teamId,
        CancellationToken cancellationToken)
    {
        var team = await _dbContext.Teams
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == teamId && t.IsActive, cancellationToken)
            ?? throw new NotFoundException("Team was not found.");

        if (isTeamLead)
        {
            if (team.TeamLeadUserId != actorUserId)
            {
                throw new ForbiddenAppException("You do not have access to agents in another lead's team.");
            }
        }
        else
        {
            var isMember = await _dbContext.Agents
                .AsNoTracking()
                .AnyAsync(a => a.TeamId == teamId && a.UserId == actorUserId, cancellationToken);
            if (!isMember)
            {
                throw new ForbiddenAppException("You can only view agents in your own team.");
            }
        }

        var agents = await _dbContext.Agents
            .AsNoTracking()
            .Where(a => a.TeamId == teamId)
            .OrderBy(a => a.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var userIds = agents.Select(a => a.UserId).ToList();
        var users = await _dbContext.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        var agentIds = agents.Select(a => a.Id).ToList();
        var counts = await _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.AssignedAgentId != null
                && agentIds.Contains(t.AssignedAgentId.Value)
                && ActiveTicketStatuses.Contains(t.Status))
            .GroupBy(t => t.AssignedAgentId!.Value)
            .Select(g => new { AgentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.AgentId, x => x.Count, cancellationToken);

        return agents
            .Select(a =>
            {
                users.TryGetValue(a.UserId, out var user);
                return new AgentDto(
                    a.Id,
                    a.UserId,
                    a.TeamId,
                    team.Name,
                    user?.DisplayName ?? "Agent",
                    user?.Email ?? string.Empty,
                    a.IsAvailable,
                    a.MaxConcurrentTickets,
                    counts.GetValueOrDefault(a.Id, 0),
                    a.CreatedAtUtc);
            })
            .ToList();
    }

    public async Task<AgentDto> ProvisionAgentAsync(
        Guid teamLeadUserId,
        Guid teamId,
        ProvisionAgentRequest request,
        CancellationToken cancellationToken)
    {
        var team = await _dbContext.Teams
            .FirstOrDefaultAsync(t => t.Id == teamId && t.IsActive, cancellationToken)
            ?? throw new NotFoundException("Team was not found.");

        if (team.TeamLeadUserId != teamLeadUserId)
        {
            throw new ForbiddenAppException("You can only add agents to teams you lead.");
        }

        var email = request.Email.Trim();
        var existingUser = await _userManager.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            throw new ConflictException("An account with this email address already exists.");
        }

        await using IDbContextTransaction? transaction = _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            if (!await _roleManager.RoleExistsAsync(RoleNames.SupportAgent))
            {
                await _roleManager.CreateAsync(new IdentityRole<Guid>(RoleNames.SupportAgent));
            }

            var now = _timeProvider.GetUtcNow();
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                DisplayName = request.DisplayName.Trim(),
                EmailConfirmed = true,
                IsActive = true,
                CreatedAtUtc = now
            };

            var createResult = await _userManager.CreateAsync(user, request.Password);
            if (!createResult.Succeeded)
            {
                var errors = createResult.Errors
                    .GroupBy(e => e.Code.Contains("Password", StringComparison.OrdinalIgnoreCase) ? "Password" : "Email")
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
                throw new ValidationAppException(errors);
            }

            await _userManager.AddToRoleAsync(user, RoleNames.SupportAgent);

            var agent = new Agent
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                TeamId = team.Id,
                IsAvailable = true,
                MaxConcurrentTickets = request.MaxConcurrentTickets,
                CreatedAtUtc = now
            };

            _dbContext.Agents.Add(agent);
            _dbContext.AuditLogs.Add(new AuditLog
            {
                AggregateId = agent.Id,
                EventType = "AgentProvisioned",
                ActorUserId = teamLeadUserId,
                PayloadJson = JsonSerializer.Serialize(new
                {
                    agentId = agent.Id,
                    userId = user.Id,
                    teamId = team.Id
                }),
                CreatedAtUtc = now
            });

            await _dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new AgentDto(
                agent.Id,
                user.Id,
                team.Id,
                team.Name,
                user.DisplayName,
                user.Email!,
                agent.IsAvailable,
                agent.MaxConcurrentTickets,
                0,
                agent.CreatedAtUtc);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    public async Task<AgentDto> UpdateAgentAsync(
        Guid actorUserId,
        bool isTeamLead,
        Guid agentId,
        UpdateAgentRequest request,
        CancellationToken cancellationToken)
    {
        var agent = await _dbContext.Agents
            .Include(a => a.Team)
            .FirstOrDefaultAsync(a => a.Id == agentId, cancellationToken)
            ?? throw new NotFoundException("Agent was not found.");

        if (isTeamLead)
        {
            if (agent.Team is null || agent.Team.TeamLeadUserId != actorUserId)
            {
                throw new ForbiddenAppException("You can only manage agents in teams you lead.");
            }
        }
        else
        {
            if (agent.UserId != actorUserId)
            {
                throw new ForbiddenAppException("Agents can only update their own availability.");
            }

            if (request.MaxConcurrentTickets.HasValue)
            {
                throw new ForbiddenAppException("Only a Team Lead can modify agent capacity.");
            }
        }

        if (request.IsAvailable.HasValue)
        {
            agent.IsAvailable = request.IsAvailable.Value;
        }

        if (request.MaxConcurrentTickets.HasValue)
        {
            agent.MaxConcurrentTickets = request.MaxConcurrentTickets.Value;
        }

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = agent.Id,
            EventType = "AgentUpdated",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                agentId = agent.Id,
                isAvailable = agent.IsAvailable,
                maxConcurrentTickets = agent.MaxConcurrentTickets
            }),
            CreatedAtUtc = _timeProvider.GetUtcNow()
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        var user = await _dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == agent.UserId, cancellationToken);

        var activeCount = await _dbContext.Tickets
            .AsNoTracking()
            .CountAsync(t => t.AssignedAgentId == agent.Id && ActiveTicketStatuses.Contains(t.Status), cancellationToken);

        return new AgentDto(
            agent.Id,
            agent.UserId,
            agent.TeamId,
            agent.Team?.Name ?? string.Empty,
            user?.DisplayName ?? "Agent",
            user?.Email ?? string.Empty,
            agent.IsAvailable,
            agent.MaxConcurrentTickets,
            activeCount,
            agent.CreatedAtUtc);
    }
}
