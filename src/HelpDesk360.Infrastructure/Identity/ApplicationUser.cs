using Microsoft.AspNetCore.Identity;

namespace HelpDesk360.Infrastructure.Identity;

/// <summary>
/// ASP.NET Core Identity user record linked to Customer, Agent, or Team Lead profiles.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
