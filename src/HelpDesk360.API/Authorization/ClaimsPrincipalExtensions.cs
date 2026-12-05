using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using HelpDesk360.Application.Exceptions;

namespace HelpDesk360.API.Authorization;

internal static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? user.FindFirstValue(JwtRegisteredClaimNames.Sub);

        if (!Guid.TryParse(raw, out var userId))
        {
            throw new UnauthorizedAppException("Authenticated token is missing a valid user identifier.");
        }

        return userId;
    }

    public static IReadOnlyList<string> GetRoles(this ClaimsPrincipal user)
    {
        return user.FindAll(ClaimTypes.Role)
            .Select(c => c.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
