using HelpDesk360.Domain.Enums;

namespace HelpDesk360.Domain.Entities;

public sealed class TicketReply : BaseEntity
{
    public Guid TicketId { get; init; }
    public Ticket? Ticket { get; set; }
    public Guid SenderUserId { get; init; }
    public required string Message { get; init; }
    public ReplyVisibility Visibility { get; init; } = ReplyVisibility.Public;
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    public ICollection<TicketAttachment> Attachments { get; init; } = [];
}
