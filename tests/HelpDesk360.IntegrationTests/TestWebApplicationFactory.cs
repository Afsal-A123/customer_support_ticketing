using HelpDesk360.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HelpDesk360.IntegrationTests;

public class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"HelpDesk360_Test_{Guid.NewGuid():N}";

    public const string TestSigningKey = "INTEGRATION-TEST-ONLY-SIGNING-KEY-32-CHARS-MIN";
    public const string TeamLeadEmail = "lead@helpdesk360.test";
    public const string TeamLeadPassword = "LeadPassword123";
    public const string AgentEmail = "agent@helpdesk360.test";
    public const string AgentPassword = "AgentPassword123";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=ignored_in_test",
                ["Jwt:Issuer"] = "HelpDesk360.API",
                ["Jwt:Audience"] = "HelpDesk360.Client",
                ["Jwt:SigningKey"] = TestSigningKey,
                ["Jwt:AccessTokenMinutes"] = "30",
                ["RateLimiting:AuthPermitLimit"] = "1000",
                ["RateLimiting:AiPermitLimit"] = "1000",
                ["Messaging:EnableOutboxWorker"] = "false",
                ["SlaClock:EnableLocalMonitor"] = "false",
                ["Seed:EnableDemoUsers"] = "true",
                ["Seed:TeamLeadEmail"] = TeamLeadEmail,
                ["Seed:TeamLeadPassword"] = TeamLeadPassword,
                ["Seed:TeamLeadDisplayName"] = "Test Team Lead",
                ["Seed:AgentEmail"] = AgentEmail,
                ["Seed:AgentPassword"] = AgentPassword,
                ["Seed:AgentDisplayName"] = "Test Support Agent"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.RemoveAll<AppDbContext>();

            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
        });
    }
}
