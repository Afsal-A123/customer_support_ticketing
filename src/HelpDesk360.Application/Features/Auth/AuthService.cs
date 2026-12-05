using FluentValidation;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Contracts.Auth;

namespace HelpDesk360.Application.Features.Auth;

public interface IAuthService
{
    Task<AuthResponse> RegisterCustomerAsync(RegisterCustomerRequest request, CancellationToken cancellationToken);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken);
    Task<UserProfileDto> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken);
}

public sealed class AuthService : IAuthService
{
    private readonly IValidator<RegisterCustomerRequest> _registerValidator;
    private readonly IValidator<LoginRequest> _loginValidator;
    private readonly IIdentityAuthService _identityAuthService;

    public AuthService(
        IValidator<RegisterCustomerRequest> registerValidator,
        IValidator<LoginRequest> loginValidator,
        IIdentityAuthService identityAuthService)
    {
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _identityAuthService = identityAuthService;
    }

    public async Task<AuthResponse> RegisterCustomerAsync(
        RegisterCustomerRequest request,
        CancellationToken cancellationToken)
    {
        await ValidateAndThrowAsync(_registerValidator, request, cancellationToken);
        return await _identityAuthService.RegisterCustomerAsync(request, cancellationToken);
    }

    public async Task<AuthResponse> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        await ValidateAndThrowAsync(_loginValidator, request, cancellationToken);
        return await _identityAuthService.LoginAsync(request, cancellationToken);
    }

    public Task<UserProfileDto> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return _identityAuthService.GetUserProfileAsync(userId, cancellationToken);
    }

    private static async Task ValidateAndThrowAsync<T>(
        IValidator<T> validator,
        T instance,
        CancellationToken cancellationToken)
    {
        var result = await validator.ValidateAsync(instance, cancellationToken);
        if (result.IsValid)
        {
            return;
        }

        var errors = result.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(
                g => g.Key,
                g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

        throw new ValidationAppException(errors);
    }
}
