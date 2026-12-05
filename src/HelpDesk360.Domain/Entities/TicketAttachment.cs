namespace HelpDesk360.Domain.Entities;

public sealed class TicketAttachment : BaseEntity
{
    public Guid TicketId { get; init; }
    public Ticket? Ticket { get; set; }
    public Guid? ReplyId { get; init; }
    public TicketReply? Reply { get; set; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public long SizeBytes { get; init; }
    public required string StorageKey { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
