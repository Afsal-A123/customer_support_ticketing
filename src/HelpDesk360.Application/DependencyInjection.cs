using FluentValidation;
using HelpDesk360.Application.Features.Auth;
using HelpDesk360.Application.Features.Teams;
using HelpDesk360.Application.Features.Tickets;
using Microsoft.Extensions.DependencyInjection;

namespace HelpDesk360.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ITicketService, TicketService>();
        services.AddScoped<ITeamAgentService, TeamAgentService>();
        return services;
    }
}
