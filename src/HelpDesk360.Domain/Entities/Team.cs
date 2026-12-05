namespace HelpDesk360.Domain.Entities;

public sealed class Team : BaseEntity
{
    public required string Name { get; set; }
    public Guid TeamLeadUserId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    public ICollection<Agent> Agents { get; init; } = [];
    public AssignmentState? AssignmentState { get; set; }
}
