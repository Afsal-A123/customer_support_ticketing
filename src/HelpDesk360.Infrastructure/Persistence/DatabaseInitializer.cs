using HelpDesk360.Contracts.Common;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HelpDesk360.Infrastructure.Persistence;

public sealed class DatabaseInitializer
{
    private readonly AppDbContext _dbContext;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(
        AppDbContext dbContext,
        RoleManager<IdentityRole<Guid>> roleManager,
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration,
        ILogger<DatabaseInitializer> logger)
    {
        _dbContext = dbContext;
        _roleManager = roleManager;
        _userManager = userManager;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_dbContext.Database.IsRelational())
        {
            await _dbContext.Database.MigrateAsync(cancellationToken);
        }
        else
        {
            await _dbContext.Database.EnsureCreatedAsync(cancellationToken);
        }

        await SeedRolesAsync();
        await SeedPrioritiesAndSlaPoliciesAsync(cancellationToken);
        await SeedConfiguredStaffAsync(cancellationToken);
    }

    private async Task SeedRolesAsync()
    {
        foreach (var roleName in RoleNames.All)
        {
            if (!await _roleManager.RoleExistsAsync(roleName))
            {
                await _roleManager.CreateAsync(new IdentityRole<Guid>(roleName));
            }
        }
    }

    private async Task SeedPrioritiesAndSlaPoliciesAsync(CancellationToken cancellationToken)
    {
        if (await _dbContext.Priorities.AnyAsync(cancellationToken))
        {
            return;
        }

        var priorities = new (string Name, int SortOrder, int FirstResponseMinutes, int ResolutionMinutes, int WarningMinutes)[]
        {
            ("Critical", 1, 15, 120, 5),
            ("High", 2, 30, 240, 10),
            ("Medium", 3, 120, 720, 30),
            ("Low", 4, 240, 1440, 60)
        };

        foreach (var item in priorities)
        {
            var priority = new Priority
            {
                Id = Guid.NewGuid(),
                Name = item.Name,
                SortOrder = item.SortOrder,
                IsActive = true
            };

            _dbContext.Priorities.Add(priority);
            _dbContext.SlaPolicies.Add(new SlaPolicy
            {
                Id = Guid.NewGuid(),
                PriorityId = priority.Id,
                FirstResponseMinutes = item.FirstResponseMinutes,
                ResolutionMinutes = item.ResolutionMinutes,
                WarningThresholdMinutes = item.WarningMinutes,
                IsActive = true
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Seeded default priorities and SLA policies.");
    }

    private async Task SeedConfiguredStaffAsync(CancellationToken cancellationToken)
    {
        if (!bool.TryParse(_configuration["Seed:EnableDemoUsers"], out var enableDemoUsers) || !enableDemoUsers)
        {
            return;
        }

        var leadEmail = _configuration["Seed:TeamLeadEmail"];
        var leadPassword = _configuration["Seed:TeamLeadPassword"];
        if (string.IsNullOrWhiteSpace(leadEmail) || string.IsNullOrWhiteSpace(leadPassword))
        {
            return;
        }

        var leadUser = await EnsureStaffUserAsync(
            leadEmail,
            leadPassword,
            _configuration["Seed:TeamLeadDisplayName"] ?? "Default Team Lead",
            RoleNames.TeamLead);

        if (leadUser is null)
        {
            return;
        }

        var team = await _dbContext.Teams
            .FirstOrDefaultAsync(t => t.Name == "General Support", cancellationToken);

        if (team is null)
        {
            team = new Team
            {
                Id = Guid.NewGuid(),
                Name = "General Support",
                TeamLeadUserId = leadUser.Id,
                IsActive = true
            };
            _dbContext.Teams.Add(team);
            _dbContext.AssignmentStates.Add(new AssignmentState
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        var agentEmail = _configuration["Seed:AgentEmail"];
        var agentPassword = _configuration["Seed:AgentPassword"];
        if (!string.IsNullOrWhiteSpace(agentEmail) && !string.IsNullOrWhiteSpace(agentPassword))
        {
            var agentUser = await EnsureStaffUserAsync(
                agentEmail,
                agentPassword,
                _configuration["Seed:AgentDisplayName"] ?? "Default Support Agent",
                RoleNames.SupportAgent);

            if (agentUser is not null && !await _dbContext.Agents.AnyAsync(a => a.UserId == agentUser.Id, cancellationToken))
            {
                _dbContext.Agents.Add(new Agent
                {
                    Id = Guid.NewGuid(),
                    UserId = agentUser.Id,
                    TeamId = team.Id,
                    IsAvailable = true,
                    MaxConcurrentTickets = 10
                });
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
        }
    }

    private async Task<ApplicationUser?> EnsureStaffUserAsync(
        string email,
        string password,
        string displayName,
        string role)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user is not null)
        {
            return user;
        }

        user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            DisplayName = displayName,
            EmailConfirmed = true,
            IsActive = true
        };

        var result = await _userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            _logger.LogWarning("Failed to seed staff account {Email}: {Errors}",
                email,
                string.Join(", ", result.Errors.Select(e => e.Description)));
            return null;
        }

        await _userManager.AddToRoleAsync(user, role);
        return user;
    }
}

public static class DatabaseInitializerExtensions
{
    public static async Task InitializeDatabaseAsync(this IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
        await initializer.InitializeAsync();
    }
}
