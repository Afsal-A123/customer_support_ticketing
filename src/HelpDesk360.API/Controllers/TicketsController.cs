using HelpDesk360.API.Authorization;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HelpDesk360.API.Controllers;

[ApiController]
[Route("api/v1/tickets")]
[Authorize]
public sealed class TicketsController : ControllerBase
{
    private readonly ITicketService _ticketService;

    public TicketsController(ITicketService ticketService)
    {
        _ticketService = ticketService;
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Customer)]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<HttpValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TicketDetailDto>> CreateTicket(
        [FromBody] CreateTicketRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var created = await _ticketService.CreateTicketAsync(userId, request, cancellationToken);
        return CreatedAtAction(nameof(GetTicketById), new { id = created.Id }, created);
    }

    [HttpGet("mine")]
    [Authorize(Roles = RoleNames.Customer)]
    [ProducesResponseType<PagedResult<TicketSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<TicketSummaryDto>>> GetMyTickets(
        [FromQuery] TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var result = await _ticketService.GetMyTicketsAsync(userId, filter, cancellationToken);
        return Ok(result);
    }

    [HttpGet]
    [Authorize(Roles = $"{RoleNames.SupportAgent},{RoleNames.TeamLead}")]
    [ProducesResponseType<PagedResult<TicketSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<TicketSummaryDto>>> GetTickets(
        [FromQuery] TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var roles = User.GetRoles();
        var result = await _ticketService.GetStaffTicketsAsync(userId, roles, filter, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetailDto>> GetTicketById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var roles = User.GetRoles();
        var detail = await _ticketService.GetTicketByIdAsync(userId, roles, id, cancellationToken);
        return Ok(detail);
    }

    [HttpPost("{id:guid}/assignments")]
    [Authorize(Roles = RoleNames.TeamLead)]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetailDto>> AssignTicket(
        Guid id,
        [FromBody] AssignTicketRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var updated = await _ticketService.AssignTicketAsync(userId, id, request, cancellationToken);
        return Ok(updated);
    }
}
