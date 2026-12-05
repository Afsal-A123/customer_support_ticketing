namespace HelpDesk360.Domain.Entities;

/// <summary>
/// Tracks processed integration events per consumer for idempotent message handling.
/// </summary>
public sealed class ProcessedEvent : BaseEntity
{
    public Guid EventId { get; init; }
    public required string ConsumerName { get; init; }
    public required string EventType { get; init; }
    public DateTimeOffset ProcessedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
