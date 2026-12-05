using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Contracts.Sla;
using HelpDesk360.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.Infrastructure.Persistence;

public sealed class SlaPolicyStore : ISlaPolicyStore
{
    private readonly AppDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public SlaPolicyStore(AppDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<SlaPolicyDto>> GetPoliciesAsync(CancellationToken cancellationToken)
    {
        return await _dbContext.SlaPolicies
            .AsNoTracking()
            .Include(s => s.Priority)
            .OrderBy(s => s.Priority!.SortOrder)
            .ThenByDescending(s => s.CreatedAtUtc)
            .Select(s => new SlaPolicyDto(
                s.Id,
                s.PriorityId,
                s.Priority!.Name,
                s.FirstResponseMinutes,
                s.ResolutionMinutes,
                s.WarningThresholdMinutes,
                s.IsActive,
                s.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<SlaPolicyDto> CreatePolicyAsync(
        Guid actorUserId,
        CreateSlaPolicyRequest request,
        CancellationToken cancellationToken)
    {
        var priority = await _dbContext.Priorities
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PriorityId && p.IsActive, cancellationToken)
            ?? throw new NotFoundException("Priority was not found or is inactive.");

        var existingActive = await _dbContext.SlaPolicies
            .Where(s => s.PriorityId == priority.Id && s.IsActive)
            .ToListAsync(cancellationToken);

        foreach (var previous in existingActive)
        {
            previous.IsActive = false;
        }

        var now = _timeProvider.GetUtcNow();
        var policy = new SlaPolicy
        {
            Id = Guid.NewGuid(),
            PriorityId = priority.Id,
            FirstResponseMinutes = request.FirstResponseMinutes,
            ResolutionMinutes = request.ResolutionMinutes,
            WarningThresholdMinutes = request.WarningThresholdMinutes,
            IsActive = true,
            CreatedAtUtc = now
        };

        _dbContext.SlaPolicies.Add(policy);
        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = policy.Id,
            EventType = "SlaPolicyCreated",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                policyId = policy.Id,
                priorityId = priority.Id,
                firstResponseMinutes = policy.FirstResponseMinutes,
                resolutionMinutes = policy.ResolutionMinutes,
                warningThresholdMinutes = policy.WarningThresholdMinutes
            }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new SlaPolicyDto(
            policy.Id,
            priority.Id,
            priority.Name,
            policy.FirstResponseMinutes,
            policy.ResolutionMinutes,
            policy.WarningThresholdMinutes,
            policy.IsActive,
            policy.CreatedAtUtc);
    }

    public async Task<SlaPolicyDto> UpdatePolicyAsync(
        Guid actorUserId,
        Guid policyId,
        UpdateSlaPolicyRequest request,
        CancellationToken cancellationToken)
    {
        var policy = await _dbContext.SlaPolicies
            .Include(s => s.Priority)
            .FirstOrDefaultAsync(s => s.Id == policyId, cancellationToken)
            ?? throw new NotFoundException("SLA policy was not found.");

        if (request.IsActive && !policy.IsActive)
        {
            var others = await _dbContext.SlaPolicies
                .Where(s => s.PriorityId == policy.PriorityId && s.Id != policy.Id && s.IsActive)
                .ToListAsync(cancellationToken);
            foreach (var other in others)
            {
                other.IsActive = false;
            }
        }

        policy.FirstResponseMinutes = request.FirstResponseMinutes;
        policy.ResolutionMinutes = request.ResolutionMinutes;
        policy.WarningThresholdMinutes = request.WarningThresholdMinutes;
        policy.IsActive = request.IsActive;

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = policy.Id,
            EventType = "SlaPolicyUpdated",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                policyId = policy.Id,
                firstResponseMinutes = policy.FirstResponseMinutes,
                resolutionMinutes = policy.ResolutionMinutes,
                warningThresholdMinutes = policy.WarningThresholdMinutes,
                isActive = policy.IsActive
            }),
            CreatedAtUtc = _timeProvider.GetUtcNow()
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new SlaPolicyDto(
            policy.Id,
            policy.PriorityId,
            policy.Priority?.Name ?? string.Empty,
            policy.FirstResponseMinutes,
            policy.ResolutionMinutes,
            policy.WarningThresholdMinutes,
            policy.IsActive,
            policy.CreatedAtUtc);
    }
}
