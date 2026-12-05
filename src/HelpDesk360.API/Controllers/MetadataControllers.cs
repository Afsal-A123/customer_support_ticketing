using HelpDesk360.API.Authorization;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Sla;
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
    private readonly ISlaPolicyService _slaPolicyService;

    public SlaPoliciesController(ISlaPolicyService slaPolicyService)
    {
        _slaPolicyService = slaPolicyService;
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SlaPolicyDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SlaPolicyDto>>> GetPolicies(CancellationToken cancellationToken)
    {
        var policies = await _slaPolicyService.GetPoliciesAsync(cancellationToken);
        return Ok(policies);
    }

    [HttpPost]
    [ProducesResponseType<SlaPolicyDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<SlaPolicyDto>> CreatePolicy(
        [FromBody] CreateSlaPolicyRequest request,
        CancellationToken cancellationToken)
    {
        var created = await _slaPolicyService.CreatePolicyAsync(User.GetUserId(), request, cancellationToken);
        return Created($"/api/v1/sla-policies/{created.Id}", created);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<SlaPolicyDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SlaPolicyDto>> UpdatePolicy(
        Guid id,
        [FromBody] UpdateSlaPolicyRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _slaPolicyService.UpdatePolicyAsync(User.GetUserId(), id, request, cancellationToken);
        return Ok(updated);
    }
}
