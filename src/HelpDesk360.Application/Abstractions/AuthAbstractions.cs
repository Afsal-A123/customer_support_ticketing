using HelpDesk360.Contracts.Auth;

namespace HelpDesk360.Application.Abstractions;

/// <summary>
/// Handles user registration, authentication, and profile lookup against Identity storage.
/// </summary>
public interface IIdentityAuthService
{
    Task<AuthResponse> RegisterCustomerAsync(RegisterCustomerRequest request, CancellationToken cancellationToken);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken);
    Task<UserProfileDto> GetUserProfileAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// Issues signed JWT access tokens for authenticated users.
/// </summary>
public interface IJwtTokenGenerator
{
    (string Token, DateTimeOffset ExpiresAtUtc) GenerateToken(
        Guid userId,
        string email,
        string displayName,
        IReadOnlyList<string> roles);
}
