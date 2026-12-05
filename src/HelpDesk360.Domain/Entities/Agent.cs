namespace HelpDesk360.Domain.Entities;

public sealed class Agent : BaseEntity
{
    public Guid UserId { get; init; }
    public Guid TeamId { get; set; }
    public Team? Team { get; set; }
    public bool IsAvailable { get; set; } = true;
    public int MaxConcurrentTickets { get; set; } = 10;
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    public ICollection<Ticket> AssignedTickets { get; init; } = [];
}
