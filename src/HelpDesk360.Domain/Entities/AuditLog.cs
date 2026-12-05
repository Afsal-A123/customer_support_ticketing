namespace HelpDesk360.Domain.Entities;

public sealed class AuditLog : BaseEntity
{
    public Guid AggregateId { get; init; }
    public required string EventType { get; init; }
    public Guid? ActorUserId { get; init; }
    public required string PayloadJson { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
