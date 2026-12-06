using HelpDesk360.Application.Abstractions;
using HelpDesk360.Infrastructure.AI;
using HelpDesk360.Infrastructure.Email;
using HelpDesk360.Infrastructure.Identity;
using HelpDesk360.Infrastructure.Messaging;
using HelpDesk360.Infrastructure.Persistence;
using HelpDesk360.Infrastructure.Search;
using HelpDesk360.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HelpDesk360.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);

        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be configured.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredLength = 8;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>();

        services.Configure<JwtOptions>(options =>
        {
            var section = configuration.GetSection(JwtOptions.SectionName);
            options.Issuer = section[nameof(JwtOptions.Issuer)] ?? options.Issuer;
            options.Audience = section[nameof(JwtOptions.Audience)] ?? options.Audience;
            options.SigningKey = section[nameof(JwtOptions.SigningKey)] ?? options.SigningKey;
            if (int.TryParse(section[nameof(JwtOptions.AccessTokenMinutes)], out var minutes) && minutes > 0)
            {
                options.AccessTokenMinutes = minutes;
            }
        });
        services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddScoped<IIdentityAuthService, IdentityAuthService>();
        services.AddScoped<ITicketWorkflowStore, TicketWorkflowStore>();
        services.AddScoped<ITicketConversationStore, TicketConversationWorkflowStore>();
        services.AddScoped<ITeamAgentWorkflowStore, TeamAgentWorkflowStore>();
        services.AddScoped<ISlaPolicyStore, SlaPolicyStore>();
        services.AddScoped<IReportStore, ReportStore>();
        services.AddScoped<IChatWorkflowStore, ChatWorkflowStore>();
        services.AddScoped<IKnowledgeWorkflowStore, KnowledgeWorkflowStore>();
        services.AddScoped<IAiAssistanceStore, AiAssistanceStore>();

        var azureOpenAiOptions = new AzureOpenAiOptions();
        var openAiSection = configuration.GetSection(AzureOpenAiOptions.SectionName);
        if (bool.TryParse(openAiSection[nameof(AzureOpenAiOptions.Enabled)], out var openAiEnabled))
        {
            azureOpenAiOptions.Enabled = openAiEnabled;
        }
        azureOpenAiOptions.Endpoint = openAiSection[nameof(AzureOpenAiOptions.Endpoint)] ?? string.Empty;
        azureOpenAiOptions.ApiKey = openAiSection[nameof(AzureOpenAiOptions.ApiKey)] ?? string.Empty;
        azureOpenAiOptions.ChatDeployment = openAiSection[nameof(AzureOpenAiOptions.ChatDeployment)] ?? string.Empty;
        azureOpenAiOptions.EmbeddingDeployment = openAiSection[nameof(AzureOpenAiOptions.EmbeddingDeployment)] ?? string.Empty;
        azureOpenAiOptions.ApiVersion = openAiSection[nameof(AzureOpenAiOptions.ApiVersion)] ?? azureOpenAiOptions.ApiVersion;

        services.Configure<AzureOpenAiOptions>(options =>
        {
            options.Enabled = azureOpenAiOptions.Enabled;
            options.Endpoint = azureOpenAiOptions.Endpoint;
            options.ApiKey = azureOpenAiOptions.ApiKey;
            options.ChatDeployment = azureOpenAiOptions.ChatDeployment;
            options.EmbeddingDeployment = azureOpenAiOptions.EmbeddingDeployment;
            options.ApiVersion = azureOpenAiOptions.ApiVersion;
        });

        var azureSearchOptions = new AzureSearchOptions();
        var searchSection = configuration.GetSection(AzureSearchOptions.SectionName);
        if (bool.TryParse(searchSection[nameof(AzureSearchOptions.Enabled)], out var searchEnabled))
        {
            azureSearchOptions.Enabled = searchEnabled;
        }
        azureSearchOptions.Endpoint = searchSection[nameof(AzureSearchOptions.Endpoint)] ?? string.Empty;
        azureSearchOptions.ApiKey = searchSection[nameof(AzureSearchOptions.ApiKey)] ?? string.Empty;
        azureSearchOptions.IndexName = searchSection[nameof(AzureSearchOptions.IndexName)] ?? azureSearchOptions.IndexName;
        azureSearchOptions.ApiVersion = searchSection[nameof(AzureSearchOptions.ApiVersion)] ?? azureSearchOptions.ApiVersion;

        services.Configure<AzureSearchOptions>(options =>
        {
            options.Enabled = azureSearchOptions.Enabled;
            options.Endpoint = azureSearchOptions.Endpoint;
            options.ApiKey = azureSearchOptions.ApiKey;
            options.IndexName = azureSearchOptions.IndexName;
            options.ApiVersion = azureSearchOptions.ApiVersion;
        });

        if (azureSearchOptions.IsConfigured || azureOpenAiOptions.IsEmbeddingConfigured || azureOpenAiOptions.IsChatConfigured)
        {
            services.AddKeyedSingleton("AzureAiHttpClient", (_, _) =>
                new HttpClient(new SocketsHttpHandler
                {
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5)
                }));
        }

        if (azureSearchOptions.IsConfigured)
        {
            services.AddScoped<IKnowledgeSearchIndex>(sp => new AzureAiSearchIndex(
                sp.GetRequiredKeyedService<HttpClient>("AzureAiHttpClient"),
                sp.GetRequiredService<IOptions<AzureSearchOptions>>()));
        }
        else
        {
            services.AddScoped<IKnowledgeSearchIndex, LocalKnowledgeSearchIndex>();
        }

        if (azureOpenAiOptions.IsEmbeddingConfigured)
        {
            services.AddSingleton<IEmbeddingGenerator>(sp => new AzureOpenAiEmbeddingGenerator(
                sp.GetRequiredKeyedService<HttpClient>("AzureAiHttpClient"),
                sp.GetRequiredService<IOptions<AzureOpenAiOptions>>()));
        }
        else
        {
            services.AddSingleton<IEmbeddingGenerator, LocalHashEmbeddingGenerator>();
        }

        if (azureOpenAiOptions.IsChatConfigured)
        {
            services.AddSingleton<IAiDraftGenerator>(sp => new AzureOpenAiDraftGenerator(
                sp.GetRequiredKeyedService<HttpClient>("AzureAiHttpClient"),
                sp.GetRequiredService<IOptions<AzureOpenAiOptions>>()));
        }
        else
        {
            services.AddSingleton<IAiDraftGenerator, LocalGroundedAiDraftGenerator>();
        }
        services.AddScoped<IOutboxProcessor, OutboxProcessor>();
        services.AddScoped<ISlaEscalationService, SlaEscalationService>();
        services.AddScoped<IEventBusPublisher, InProcessEventBus>();
        services.AddScoped<IIntegrationEventConsumer, IdempotentAuditEventConsumer>();
        services.AddScoped<IIntegrationEventConsumer, EmailNotificationEventConsumer>();
        services.AddSingleton<INotificationSender, LoggingNotificationSender>();
        services.AddSingleton<IFileStorageService, LocalFileStorageService>();

        services.Configure<EmailOptions>(options =>
        {
            var section = configuration.GetSection(EmailOptions.SectionName);
            options.Provider = section[nameof(EmailOptions.Provider)] ?? options.Provider;
            options.FromAddress = section[nameof(EmailOptions.FromAddress)] ?? options.FromAddress;
            options.SmtpHost = section[nameof(EmailOptions.SmtpHost)] ?? options.SmtpHost;
            if (int.TryParse(section[nameof(EmailOptions.SmtpPort)], out var port) && port > 0)
            {
                options.SmtpPort = port;
            }
            options.SmtpUsername = section[nameof(EmailOptions.SmtpUsername)] ?? options.SmtpUsername;
            options.SmtpPassword = section[nameof(EmailOptions.SmtpPassword)] ?? options.SmtpPassword;
            if (bool.TryParse(section[nameof(EmailOptions.UseSsl)], out var useSsl))
            {
                options.UseSsl = useSsl;
            }
        });

        var emailProvider = configuration["Email:Provider"];
        if (string.Equals(emailProvider, "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IEmailSender, SmtpEmailSender>();
        }
        else
        {
            services.AddScoped<IEmailSender, LoggingEmailSender>();
        }

        services.AddScoped<DatabaseInitializer>();

        return services;
    }
}
