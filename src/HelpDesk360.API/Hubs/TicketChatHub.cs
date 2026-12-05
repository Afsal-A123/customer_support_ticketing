using HelpDesk360.API.Authorization;
using HelpDesk360.Application.Features.Chat;
using HelpDesk360.Contracts.Chat;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace HelpDesk360.API.Hubs;

[Authorize]
public sealed class TicketChatHub : Hub
{
    private readonly IChatService _chatService;

    public TicketChatHub(IChatService chatService)
    {
        _chatService = chatService;
    }

    public static string GroupName(Guid sessionId) => $"chat-{sessionId:N}";

    public async Task JoinSession(Guid sessionId)
    {
        var user = Context.User ?? throw new HubException("Authentication is required.");
        await _chatService.EnsureAuthorizedParticipantAsync(
            user.GetUserId(),
            user.GetRoles(),
            sessionId,
            Context.ConnectionAborted);

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(sessionId), Context.ConnectionAborted);
    }

    public Task LeaveSession(Guid sessionId)
    {
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(sessionId), Context.ConnectionAborted);
    }

    public async Task<ChatMessageDto> SendMessage(Guid sessionId, string message)
    {
        var user = Context.User ?? throw new HubException("Authentication is required.");
        var saved = await _chatService.AddMessageAsync(
            user.GetUserId(),
            user.GetRoles(),
            sessionId,
            new SendChatMessageRequest(message),
            Context.ConnectionAborted);

        await Clients.Group(GroupName(sessionId))
            .SendAsync("ReceiveChatMessage", saved, Context.ConnectionAborted);

        return saved;
    }
}
