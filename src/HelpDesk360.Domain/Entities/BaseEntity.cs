namespace HelpDesk360.Domain.Entities;

/// <summary>
/// Base entity with a GUID primary key.
/// </summary>
public abstract class BaseEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
}
