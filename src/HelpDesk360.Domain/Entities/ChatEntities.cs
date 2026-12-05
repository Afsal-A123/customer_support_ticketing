using HelpDesk360.Domain.Enums;

namespace HelpDesk360.Domain.Entities;

public sealed class ChatSession : BaseEntity
{
    public Guid CustomerId { get; init; }
    public Customer? Customer { get; set; }
    public Guid? AssignedAgentId { get; set; }
    public Agent? AssignedAgent { get; set; }
    public Guid? TicketId { get; set; }
    public Ticket? Ticket { get; set; }
    public required string Subject { get; set; }
    public ChatSessionStatus Status { get; set; } = ChatSessionStatus.Active;
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<ChatMessage> Messages { get; init; } = [];
}

public sealed class ChatMessage : BaseEntity
{
    public Guid ChatSessionId { get; init; }
    public ChatSession? ChatSession { get; set; }
    public Guid SenderUserId { get; init; }
    public required string Message { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
