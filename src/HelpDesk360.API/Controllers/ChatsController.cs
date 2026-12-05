using HelpDesk360.API.Authorization;
using HelpDesk360.API.Hubs;
using HelpDesk360.Application.Features.Chat;
using HelpDesk360.Contracts.Chat;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace HelpDesk360.API.Controllers;

[ApiController]
[Route("api/v1/chats")]
[Authorize]
public sealed class ChatsController : ControllerBase
{
    private readonly IChatService _chatService;
    private readonly IHubContext<TicketChatHub> _hubContext;

    public ChatsController(IChatService chatService, IHubContext<TicketChatHub> hubContext)
    {
        _chatService = chatService;
        _hubContext = hubContext;
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Customer)]
    [ProducesResponseType<ChatSessionDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ChatSessionDto>> StartSession(
        [FromBody] StartChatSessionRequest request,
        CancellationToken cancellationToken)
    {
        var created = await _chatService.StartSessionAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(GetSessionDetail), new { id = created.Id }, created);
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ChatSessionDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ChatSessionDto>>> GetSessions(CancellationToken cancellationToken)
    {
        var sessions = await _chatService.GetSessionsAsync(
            User.GetUserId(),
            User.GetRoles(),
            cancellationToken);
        return Ok(sessions);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ChatSessionDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ChatSessionDetailDto>> GetSessionDetail(
        Guid id,
        CancellationToken cancellationToken)
    {
        var detail = await _chatService.GetSessionDetailAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            cancellationToken);
        return Ok(detail);
    }

    [HttpPost("{id:guid}/messages")]
    [ProducesResponseType<ChatMessageDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ChatMessageDto>> SendMessage(
        Guid id,
        [FromBody] SendChatMessageRequest request,
        CancellationToken cancellationToken)
    {
        var saved = await _chatService.AddMessageAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            request,
            cancellationToken);

        await _hubContext.Clients.Group(TicketChatHub.GroupName(id))
            .SendAsync("ReceiveChatMessage", saved, cancellationToken);

        return Created($"/api/v1/chats/{id}", saved);
    }

    [HttpPost("{id:guid}/convert-to-ticket")]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TicketDetailDto>> ConvertToTicket(
        Guid id,
        [FromBody] ConvertChatToTicketRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = await _chatService.ConvertToTicketAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            request,
            cancellationToken);

        return Created($"/api/v1/tickets/{ticket.Id}", ticket);
    }

    [HttpPost("{id:guid}/associate-ticket")]
    [ProducesResponseType<ChatSessionDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ChatSessionDto>> AssociateTicket(
        Guid id,
        [FromBody] AssociateChatTicketRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _chatService.AssociateTicketAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            request,
            cancellationToken);

        return Ok(updated);
    }
}
