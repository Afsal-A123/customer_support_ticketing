namespace HelpDesk360.Contracts.Chat;

public sealed record StartChatSessionRequest(
    string Subject,
    Guid? TicketId = null);

public sealed record SendChatMessageRequest(string Message);

public sealed record ConvertChatToTicketRequest(
    Guid PriorityId,
    string Category,
    string? Subject = null);

public sealed record AssociateChatTicketRequest(Guid TicketId);

public sealed record ChatMessageDto(
    Guid Id,
    Guid ChatSessionId,
    Guid SenderUserId,
    string SenderDisplayName,
    string SenderRole,
    string Message,
    DateTimeOffset CreatedAtUtc);

public sealed record ChatSessionDto(
    Guid Id,
    Guid CustomerId,
    string CustomerName,
    Guid? AssignedAgentId,
    string? AssignedAgentName,
    Guid? TicketId,
    string? TicketNumber,
    string Subject,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record ChatSessionDetailDto(
    ChatSessionDto Session,
    IReadOnlyList<ChatMessageDto> Messages);
