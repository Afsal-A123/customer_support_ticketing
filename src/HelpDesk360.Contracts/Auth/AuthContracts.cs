namespace HelpDesk360.Contracts.Auth;

/// <summary>
/// Request payload for self-service customer registration.
/// </summary>
public sealed record RegisterCustomerRequest(
    string Email,
    string Password,
    string DisplayName,
    string? CompanyName,
    string? PhoneNumber);

/// <summary>
/// Request payload for password-based authentication.
/// </summary>
public sealed record LoginRequest(
    string Email,
    string Password);

/// <summary>
/// Authenticated session response containing the JWT bearer token and user profile.
/// </summary>
public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset ExpiresAtUtc,
    UserProfileDto User);

/// <summary>
/// Authenticated user profile summary without sensitive account fields.
/// </summary>
public sealed record UserProfileDto(
    Guid UserId,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles,
    Guid? CustomerId,
    Guid? AgentId,
    Guid? TeamId);
