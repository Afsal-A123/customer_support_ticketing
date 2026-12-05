using HelpDesk360.API.Authorization;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HelpDesk360.API.Controllers;

[ApiController]
[Route("api/v1/tickets/{id:guid}")]
[Authorize]
public sealed class TicketConversationController : ControllerBase
{
    private readonly ITicketConversationService _conversationService;

    public TicketConversationController(ITicketConversationService conversationService)
    {
        _conversationService = conversationService;
    }

    [HttpGet("replies")]
    [ProducesResponseType<IReadOnlyList<TicketReplyDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TicketReplyDto>>> GetReplies(
        Guid id,
        CancellationToken cancellationToken)
    {
        var replies = await _conversationService.GetRepliesAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            cancellationToken);
        return Ok(replies);
    }

    [HttpPost("replies")]
    [ProducesResponseType<TicketReplyDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TicketReplyDto>> AddPublicReply(
        Guid id,
        [FromBody] AddReplyRequest request,
        CancellationToken cancellationToken)
    {
        var reply = await _conversationService.AddPublicReplyAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            request,
            cancellationToken);
        return Created($"/api/v1/tickets/{id}/replies", reply);
    }

    [HttpPost("internal-notes")]
    [Authorize(Roles = $"{RoleNames.SupportAgent},{RoleNames.TeamLead}")]
    [ProducesResponseType<TicketReplyDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TicketReplyDto>> AddInternalNote(
        Guid id,
        [FromBody] AddReplyRequest request,
        CancellationToken cancellationToken)
    {
        var note = await _conversationService.AddInternalNoteAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            request,
            cancellationToken);
        return Created($"/api/v1/tickets/{id}/replies", note);
    }

    [HttpPatch("status")]
    [Authorize(Roles = $"{RoleNames.SupportAgent},{RoleNames.TeamLead}")]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TicketDetailDto>> UpdateStatus(
        Guid id,
        [FromBody] UpdateTicketStatusRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _conversationService.UpdateStatusAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            request,
            cancellationToken);
        return Ok(updated);
    }

    [HttpPost("resolve")]
    [Authorize(Roles = $"{RoleNames.SupportAgent},{RoleNames.TeamLead}")]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TicketDetailDto>> ResolveTicket(
        Guid id,
        CancellationToken cancellationToken)
    {
        var updated = await _conversationService.ResolveTicketAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            cancellationToken);
        return Ok(updated);
    }

    [HttpPost("reopen")]
    [ProducesResponseType<TicketDetailDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TicketDetailDto>> ReopenTicket(
        Guid id,
        [FromBody] ReopenTicketRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _conversationService.ReopenTicketAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            request,
            cancellationToken);
        return Ok(updated);
    }

    [HttpPost("attachments")]
    [RequestSizeLimit(TicketConversationService.MaxAttachmentBytes + 65536)]
    [ProducesResponseType<TicketAttachmentDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<TicketAttachmentDto>> UploadAttachment(
        Guid id,
        IFormFile? file,
        [FromForm] Guid? replyId,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["file"] = ["A file upload is required."]
            });
        }

        await using var stream = file.OpenReadStream();
        var input = new AttachmentUploadInput(
            file.FileName,
            string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
            file.Length,
            stream);

        var attachment = await _conversationService.AddAttachmentAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            replyId,
            input,
            cancellationToken);

        return Created($"/api/v1/tickets/{id}/attachments/{attachment.Id}", attachment);
    }

    [HttpGet("attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(
        Guid id,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var result = await _conversationService.GetAttachmentAsync(
            User.GetUserId(),
            User.GetRoles(),
            id,
            attachmentId,
            cancellationToken);

        return File(result.Content, result.ContentType, result.FileName);
    }
}
