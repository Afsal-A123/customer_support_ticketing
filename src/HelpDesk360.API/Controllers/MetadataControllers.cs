using HelpDesk360.Contracts.Common;
using HelpDesk360.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.API.Controllers;

[ApiController]
[Route("api/v1/priorities")]
[Authorize]
public sealed class PrioritiesController : ControllerBase
{
    private readonly AppDbContext _dbContext;

    public PrioritiesController(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActivePriorities(CancellationToken cancellationToken)
    {
        var priorities = await _dbContext.Priorities
            .AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.SortOrder)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.SortOrder
            })
            .ToListAsync(cancellationToken);

        return Ok(priorities);
    }
}

[ApiController]
[Route("api/v1/sla-policies")]
[Authorize(Roles = RoleNames.TeamLead)]
public sealed class SlaPoliciesController : ControllerBase
{
    private readonly AppDbContext _dbContext;

    public SlaPoliciesController(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPolicies(CancellationToken cancellationToken)
    {
        var policies = await _dbContext.SlaPolicies
            .AsNoTracking()
            .Include(s => s.Priority)
            .OrderBy(s => s.Priority!.SortOrder)
            .Select(s => new
            {
                s.Id,
                s.PriorityId,
                PriorityName = s.Priority!.Name,
                s.FirstResponseMinutes,
                s.ResolutionMinutes,
                s.WarningThresholdMinutes,
                s.IsActive
            })
            .ToListAsync(cancellationToken);

        return Ok(policies);
    }
}
