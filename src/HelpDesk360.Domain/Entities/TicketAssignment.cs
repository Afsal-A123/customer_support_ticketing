namespace HelpDesk360.Domain.Entities;

public sealed class TicketAssignment : BaseEntity
{
    public Guid TicketId { get; init; }
    public Ticket? Ticket { get; set; }
    public Guid AgentId { get; init; }
    public Agent? Agent { get; set; }
    public Guid? AssignedByUserId { get; init; }
    public required string Reason { get; init; }
    public DateTimeOffset AssignedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UnassignedAtUtc { get; set; }
}
