namespace HelpDesk360.Domain.Entities;

public sealed class Priority : BaseEntity
{
    public required string Name { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<SlaPolicy> SlaPolicies { get; init; } = [];
}
