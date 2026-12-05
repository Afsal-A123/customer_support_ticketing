using HelpDesk360.Domain.Enums;

namespace HelpDesk360.Domain.Entities;

public sealed class TicketEscalation : BaseEntity
{
    public Guid TicketId { get; init; }
    public Ticket? Ticket { get; set; }
    public Guid TeamLeadUserId { get; init; }
    public EscalationType EscalationType { get; init; }
    public required string Reason { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? AcknowledgedAtUtc { get; set; }
}
