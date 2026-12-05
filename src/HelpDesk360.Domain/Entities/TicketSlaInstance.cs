namespace HelpDesk360.Domain.Entities;

public sealed class TicketSlaInstance : BaseEntity
{
    public Guid TicketId { get; init; }
    public Ticket? Ticket { get; set; }
    public required string PolicySnapshotJson { get; init; }
    public DateTimeOffset ResponseDueAtUtc { get; set; }
    public DateTimeOffset ResolutionDueAtUtc { get; set; }
    public DateTimeOffset? FirstRespondedAtUtc { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public bool IsResponseBreached { get; set; }
    public bool IsResolutionBreached { get; set; }
    public DateTimeOffset? PausedAtUtc { get; set; }
    public int TotalPausedSeconds { get; set; }
    public int WorkflowVersion { get; set; } = 1;
}
