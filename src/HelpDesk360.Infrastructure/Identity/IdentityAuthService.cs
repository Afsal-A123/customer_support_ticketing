using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Contracts.Auth;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace HelpDesk360.Infrastructure.Identity;

public sealed class IdentityAuthService : IIdentityAuthService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;
    private readonly AppDbContext _dbContext;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IdentityAuthService> _logger;

    public IdentityAuthService(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole<Guid>> roleManager,
        AppDbContext dbContext,
        IJwtTokenGenerator jwtTokenGenerator,
        TimeProvider timeProvider,
        ILogger<IdentityAuthService> logger)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _dbContext = dbContext;
        _jwtTokenGenerator = jwtTokenGenerator;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<AuthResponse> RegisterCustomerAsync(
        RegisterCustomerRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim();
        var existingUser = await _userManager.FindByEmailAsync(normalizedEmail);
        if (existingUser is not null)
        {
            throw new ConflictException("An account with this email address already exists.");
        }

        await using IDbContextTransaction? transaction = _dbContext.Database.IsRelational()
            ? await _dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            if (!await _roleManager.RoleExistsAsync(RoleNames.Customer))
            {
                await _roleManager.CreateAsync(new IdentityRole<Guid>(RoleNames.Customer));
            }

            var now = _timeProvider.GetUtcNow();
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = normalizedEmail,
                Email = normalizedEmail,
                DisplayName = request.DisplayName.Trim(),
                IsActive = true,
                CreatedAtUtc = now
            };

            var createResult = await _userManager.CreateAsync(user, request.Password);
            if (!createResult.Succeeded)
            {
                var errors = createResult.Errors
                    .GroupBy(e => e.Code.Contains("Password", StringComparison.OrdinalIgnoreCase) ? "Password" : "Email")
                    .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());
                throw new ValidationAppException(errors);
            }

            var roleResult = await _userManager.AddToRoleAsync(user, RoleNames.Customer);
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException("Failed to assign Customer role to newly created user.");
            }

            var customer = new Customer
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                CompanyName = string.IsNullOrWhiteSpace(request.CompanyName) ? null : request.CompanyName.Trim(),
                PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim(),
                CreatedAtUtc = now
            };

            _dbContext.Customers.Add(customer);
            _dbContext.AuditLogs.Add(new AuditLog
            {
                AggregateId = user.Id,
                EventType = "CustomerRegistered",
                ActorUserId = user.Id,
                PayloadJson = JsonSerializer.Serialize(new { customerId = customer.Id }),
                CreatedAtUtc = now
            });

            await _dbContext.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            _logger.LogInformation("Registered customer account {UserId} with profile {CustomerId}", user.Id, customer.Id);

            IReadOnlyList<string> roles = [RoleNames.Customer];
            var (token, expiresAtUtc) = _jwtTokenGenerator.GenerateToken(
                user.Id,
                user.Email!,
                user.DisplayName,
                roles);

            var profile = new UserProfileDto(
                user.Id,
                user.Email!,
                user.DisplayName,
                roles,
                customer.Id,
                null,
                null);

            return new AuthResponse(token, expiresAtUtc, profile);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim();
        var user = await _userManager.FindByEmailAsync(normalizedEmail);
        if (user is null || !user.IsActive)
        {
            throw new UnauthorizedAppException("Invalid email or password.");
        }

        var passwordValid = await _userManager.CheckPasswordAsync(user, request.Password);
        if (!passwordValid)
        {
            _logger.LogWarning("Failed login attempt for user {UserId}", user.Id);
            throw new UnauthorizedAppException("Invalid email or password.");
        }

        var profile = await BuildUserProfileAsync(user, cancellationToken);
        var (token, expiresAtUtc) = _jwtTokenGenerator.GenerateToken(
            user.Id,
            profile.Email,
            profile.DisplayName,
            profile.Roles);

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = user.Id,
            EventType = "UserLoggedIn",
            ActorUserId = user.Id,
            PayloadJson = JsonSerializer.Serialize(new { roles = profile.Roles }),
            CreatedAtUtc = _timeProvider.GetUtcNow()
        });
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} logged in", user.Id);
        return new AuthResponse(token, expiresAtUtc, profile);
    }

    public async Task<UserProfileDto> GetUserProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            throw new NotFoundException("User account was not found.");
        }

        if (!user.IsActive)
        {
            throw new UnauthorizedAppException("User account is inactive.");
        }

        return await BuildUserProfileAsync(user, cancellationToken);
    }

    private async Task<UserProfileDto> BuildUserProfileAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        var roles = (await _userManager.GetRolesAsync(user)).ToList().AsReadOnly();

        var customerId = await _dbContext.Customers
            .AsNoTracking()
            .Where(c => c.UserId == user.Id)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var agentInfo = await _dbContext.Agents
            .AsNoTracking()
            .Where(a => a.UserId == user.Id)
            .Select(a => new { a.Id, a.TeamId })
            .FirstOrDefaultAsync(cancellationToken);

        return new UserProfileDto(
            user.Id,
            user.Email ?? string.Empty,
            user.DisplayName,
            roles,
            customerId,
            agentInfo?.Id,
            agentInfo?.TeamId);
    }
}
