using HelpDesk360.Contracts.Chat;
using HelpDesk360.Contracts.Tickets;

namespace HelpDesk360.Application.Abstractions;

public interface IChatWorkflowStore
{
    Task<ChatSessionDto> StartSessionAsync(
        Guid actorUserId,
        StartChatSessionRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ChatSessionDto>> GetSessionsAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken);

    Task<ChatSessionDetailDto> GetSessionDetailAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        CancellationToken cancellationToken);

    Task<ChatMessageDto> AddMessageAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        SendChatMessageRequest request,
        CancellationToken cancellationToken);

    Task<TicketDetailDto> ConvertToTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        ConvertChatToTicketRequest request,
        CancellationToken cancellationToken);

    Task<ChatSessionDto> AssociateTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        AssociateChatTicketRequest request,
        CancellationToken cancellationToken);

    Task EnsureAuthorizedParticipantAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        CancellationToken cancellationToken);
}
