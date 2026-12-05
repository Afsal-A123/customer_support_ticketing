using HelpDesk360.API.Authorization;
using HelpDesk360.Application.Features.Teams;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Teams;
using HelpDesk360.Contracts.Tickets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HelpDesk360.API.Controllers;

[ApiController]
[Route("api/v1/teams")]
[Authorize(Roles = $"{RoleNames.SupportAgent},{RoleNames.TeamLead}")]
public sealed class TeamsController : ControllerBase
{
    private readonly ITeamAgentService _teamAgentService;

    public TeamsController(ITeamAgentService teamAgentService)
    {
        _teamAgentService = teamAgentService;
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TeamDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TeamDto>>> GetTeams(CancellationToken cancellationToken)
    {
        var teams = await _teamAgentService.GetTeamsAsync(User.GetUserId(), User.GetRoles(), cancellationToken);
        return Ok(teams);
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.TeamLead)]
    [ProducesResponseType<TeamDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TeamDto>> CreateTeam(
        [FromBody] CreateTeamRequest request,
        CancellationToken cancellationToken)
    {
        var created = await _teamAgentService.CreateTeamAsync(User.GetUserId(), request, cancellationToken);
        return Created($"/api/v1/teams/{created.Id}/agents", created);
    }

    [HttpGet("{id:guid}/agents")]
    [ProducesResponseType<IReadOnlyList<AgentDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AgentDto>>> GetTeamAgents(
        Guid id,
        CancellationToken cancellationToken)
    {
        var agents = await _teamAgentService.GetTeamAgentsAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            cancellationToken);
        return Ok(agents);
    }

    [HttpPost("{id:guid}/agents")]
    [Authorize(Roles = RoleNames.TeamLead)]
    [ProducesResponseType<AgentDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<AgentDto>> ProvisionAgent(
        Guid id,
        [FromBody] ProvisionAgentRequest request,
        CancellationToken cancellationToken)
    {
        var created = await _teamAgentService.ProvisionAgentAsync(
            User.GetUserId(),
            id,
            request,
            cancellationToken);
        return Created($"/api/v1/teams/{id}/agents", created);
    }
}

[ApiController]
[Route("api/v1/agents")]
[Authorize(Roles = $"{RoleNames.SupportAgent},{RoleNames.TeamLead}")]
public sealed class AgentsController : ControllerBase
{
    private readonly ITeamAgentService _teamAgentService;
    private readonly ITicketService _ticketService;

    public AgentsController(ITeamAgentService teamAgentService, ITicketService ticketService)
    {
        _teamAgentService = teamAgentService;
        _ticketService = ticketService;
    }

    [HttpGet("me/tickets")]
    [Authorize(Roles = RoleNames.SupportAgent)]
    [ProducesResponseType<PagedResult<TicketSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<TicketSummaryDto>>> GetMyAssignedTickets(
        [FromQuery] TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var result = await _ticketService.GetAgentTicketsAsync(User.GetUserId(), filter, cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}")]
    [ProducesResponseType<AgentDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AgentDto>> UpdateAgent(
        Guid id,
        [FromBody] UpdateAgentRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _teamAgentService.UpdateAgentAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            request,
            cancellationToken);
        return Ok(updated);
    }
}
