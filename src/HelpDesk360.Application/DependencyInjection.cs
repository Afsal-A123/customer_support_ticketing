using FluentValidation;
using HelpDesk360.Application.Features.Auth;
using HelpDesk360.Application.Features.Chat;
using HelpDesk360.Application.Features.Knowledge;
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
        services.AddScoped<ITicketConversationService, TicketConversationService>();
        services.AddScoped<ITeamAgentService, TeamAgentService>();
        services.AddScoped<ISlaPolicyService, SlaPolicyService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IChatService, ChatService>();
        services.AddScoped<IKnowledgeService, KnowledgeService>();
        services.AddScoped<IAiAssistanceService, AiAssistanceService>();
        return services;
    }
}
