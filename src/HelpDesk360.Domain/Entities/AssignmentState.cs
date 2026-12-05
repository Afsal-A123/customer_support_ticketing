namespace HelpDesk360.Domain.Entities;

public sealed class AssignmentState : BaseEntity
{
    public Guid TeamId { get; init; }
    public Team? Team { get; set; }
    public Guid? LastAssignedAgentId { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
