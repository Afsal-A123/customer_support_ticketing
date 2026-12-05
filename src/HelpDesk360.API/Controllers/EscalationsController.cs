using HelpDesk360.API.Authorization;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HelpDesk360.API.Controllers;

[ApiController]
[Route("api/v1/escalations")]
[Authorize(Roles = RoleNames.TeamLead)]
public sealed class EscalationsController : ControllerBase
{
    private readonly ISlaEscalationService _escalationService;

    public EscalationsController(ISlaEscalationService escalationService)
    {
        _escalationService = escalationService;
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TicketEscalationDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TicketEscalationDto>>> GetEscalations(
        [FromQuery] bool unacknowledgedOnly = false,
        CancellationToken cancellationToken = default)
    {
        var items = await _escalationService.GetEscalationsAsync(
            User.GetUserId(),
            unacknowledgedOnly,
            cancellationToken);
        return Ok(items);
    }

    [HttpPost("{id:guid}/acknowledge")]
    [ProducesResponseType<TicketEscalationDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TicketEscalationDto>> Acknowledge(
        Guid id,
        CancellationToken cancellationToken)
    {
        var updated = await _escalationService.AcknowledgeEscalationAsync(
            User.GetUserId(),
            id,
            cancellationToken);
        return Ok(updated);
    }
}
