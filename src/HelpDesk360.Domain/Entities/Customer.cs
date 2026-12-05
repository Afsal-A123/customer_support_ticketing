namespace HelpDesk360.Domain.Entities;

public sealed class Customer : BaseEntity
{
    public Guid UserId { get; init; }
    public string? CompanyName { get; set; }
    public string? PhoneNumber { get; set; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    public ICollection<Ticket> Tickets { get; init; } = [];
}
