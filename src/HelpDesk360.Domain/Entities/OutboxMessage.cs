namespace HelpDesk360.Domain.Entities;

public sealed class OutboxMessage : BaseEntity
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public int SchemaVersion { get; init; } = 1;
    public Guid CorrelationId { get; init; } = Guid.NewGuid();
    public Guid? CausationId { get; init; }
    public required string EventType { get; init; }
    public required string PayloadJson { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public DateTimeOffset? DeadLetteredAtUtc { get; set; }
    public int RetryCount { get; set; }
    public string? LastError { get; set; }
}
