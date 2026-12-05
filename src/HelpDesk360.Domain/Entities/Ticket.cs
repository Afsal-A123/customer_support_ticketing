using HelpDesk360.Domain.Enums;

namespace HelpDesk360.Domain.Entities;

public sealed class Ticket : BaseEntity
{
    public required string TicketNumber { get; init; }
    public Guid CustomerId { get; init; }
    public Customer? Customer { get; set; }
    public Guid? AssignedAgentId { get; set; }
    public Agent? AssignedAgent { get; set; }
    public Guid PriorityId { get; set; }
    public Priority? Priority { get; set; }
    public required string Category { get; set; }
    public required string Subject { get; set; }
    public required string Description { get; set; }
    public TicketStatus Status { get; set; } = TicketStatus.Open;
    public TicketChannel Channel { get; init; } = TicketChannel.Web;
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ResolvedAtUtc { get; set; }

    public TicketSlaInstance? SlaInstance { get; set; }
    public ICollection<TicketReply> Replies { get; init; } = [];
    public ICollection<TicketAttachment> Attachments { get; init; } = [];
    public ICollection<TicketAssignment> Assignments { get; init; } = [];
    public ICollection<TicketEscalation> Escalations { get; init; } = [];
}
