namespace HelpDesk360.Domain.Entities;

public sealed class SlaPolicy : BaseEntity
{
    public Guid PriorityId { get; set; }
    public Priority? Priority { get; set; }
    public int FirstResponseMinutes { get; set; }
    public int ResolutionMinutes { get; set; }
    public int WarningThresholdMinutes { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
