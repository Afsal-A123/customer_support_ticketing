using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Contracts.AI;
using HelpDesk360.Contracts.Auth;
using HelpDesk360.Contracts.Knowledge;
using HelpDesk360.Contracts.Reports;
using HelpDesk360.Contracts.Tickets;
using HelpDesk360.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HelpDesk360.IntegrationTests;

public sealed class DemoScenarioAndSecurityIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public DemoScenarioAndSecurityIntegrationTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task EndToEndDemoScenario_ShouldCompleteCriticalTicketLifecycleWithEscalationAiDraftResolutionAndNoStaleWarning()
    {
        var customerToken = await RegisterAndGetTokenAsync($"demo-cust-{Guid.NewGuid():N}@acme.test");
        var leadToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.TeamLeadEmail,
            TestWebApplicationFactory.TeamLeadPassword);
        var agentToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.AgentEmail,
            TestWebApplicationFactory.AgentPassword);

        // 1. Team Lead publishes payment troubleshooting article
        var kbArticle = await PostAuthorizedAsync<CreateKnowledgeArticleRequest, KnowledgeArticleDto>(
            leadToken,
            "/api/v1/knowledge/articles",
            new CreateKnowledgeArticleRequest(
                "Payment Deducted While Transaction Failed",
                "When a payment authorization succeeds but gateway capture fails, the authorization hold drops within 24 hours. Provide the payment reference ID to expedite voiding.",
                "Billing & Payments",
                PublishImmediately: true));

        // 2. Customer creates a Critical ticket
        var priorities = await GetAuthorizedAsync<List<PriorityResponse>>(customerToken, "/api/v1/priorities");
        var critical = priorities.First(p => p.Name == "Critical");

        var ticket = await PostAuthorizedAsync<CreateTicketRequest, TicketDetailDto>(
            customerToken,
            "/api/v1/tickets",
            new CreateTicketRequest(
                "Payment deducted but transaction failed",
                "My card was charged $149.00 at checkout but the order failed with a timeout.",
                "Billing & Payments",
                critical.Id));

        ticket.AssignedAgentId.Should().NotBeNull();
        ticket.Sla.Should().NotBeNull();

        // 3. Simulate nearing-breach threshold before agent responds
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var escalationService = scope.ServiceProvider.GetRequiredService<ISlaEscalationService>();
            var outboxProcessor = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();

            var sla = await db.TicketSlaInstances.FirstAsync(s => s.TicketId == ticket.Id);
            sla.ResponseDueAtUtc = DateTimeOffset.UtcNow.AddMinutes(2);
            await db.SaveChangesAsync();

            var escalated = await escalationService.EvaluateNearingBreachAsync(
                ticket.Id,
                expectedWorkflowVersion: 1,
                "FirstResponse",
                Guid.NewGuid(),
                CancellationToken.None);
            escalated.Should().BeTrue();

            await outboxProcessor.ProcessPendingAsync(100, CancellationToken.None);
        }

        // Team Lead sees at-risk ticket and escalation record
        var escalations = await GetAuthorizedAsync<List<TicketEscalationDto>>(
            leadToken,
            "/api/v1/escalations?unacknowledgedOnly=true");
        escalations.Should().Contain(e => e.TicketId == ticket.Id && e.EscalationType == "NearingBreach");

        // 4. Agent requests grounded AI draft (must NOT auto-send)
        var draft = await PostAuthorizedAsync<object, AiDraftResponse>(
            agentToken,
            $"/api/v1/tickets/{ticket.Id}/ai-drafts",
            new { });
        draft.HasSufficientSources.Should().BeTrue();
        draft.Sources.Should().Contain(s => s.ArticleId == kbArticle.Id);

        // 5. Agent edits/approves and sends reply -> completes first-response SLA
        var approvedReply = await PostAuthorizedAsync<AddReplyRequest, TicketReplyDto>(
            agentToken,
            $"/api/v1/tickets/{ticket.Id}/replies",
            new AddReplyRequest($"{draft.DraftReply}\n\nVerified manually by agent."));
        approvedReply.Visibility.Should().Be("Public");

        // 6. Agent resolves the ticket
        var resolved = await PostAuthorizedAsync<object, TicketDetailDto>(
            agentToken,
            $"/api/v1/tickets/{ticket.Id}/resolve",
            new { });
        resolved.Status.Should().Be("Resolved");
        resolved.ResolvedAtUtc.Should().NotBeNull();
        resolved.Sla!.FirstRespondedAtUtc.Should().NotBeNull();

        // 7. Team Lead dashboard reflects resolved ticket
        var dashboard = await GetAuthorizedAsync<DashboardReportDto>(leadToken, "/api/v1/reports/dashboard");
        dashboard.TotalTickets.Should().BeGreaterThanOrEqualTo(1);
        dashboard.TicketsByStatus.Should().Contain(s => s.Label == "Resolved" && s.Count >= 1);

        // 8. Negative check: stale SLA warning/breach must NOT fire after resolution
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var escalationService = scope.ServiceProvider.GetRequiredService<ISlaEscalationService>();

            var sla = await db.TicketSlaInstances.FirstAsync(s => s.TicketId == ticket.Id);
            sla.ResolutionDueAtUtc = DateTimeOffset.UtcNow.AddMinutes(-5);
            await db.SaveChangesAsync();

            var staleWarning = await escalationService.EvaluateNearingBreachAsync(
                ticket.Id,
                expectedWorkflowVersion: 1,
                "Resolution",
                Guid.NewGuid(),
                CancellationToken.None);
            var staleBreach = await escalationService.EvaluateBreachAsync(
                ticket.Id,
                expectedWorkflowVersion: 1,
                "Resolution",
                Guid.NewGuid(),
                CancellationToken.None);

            staleWarning.Should().BeFalse();
            staleBreach.Should().BeFalse();
        }
    }

    [Fact]
    public async Task SecurityHardening_ShouldEmitSecurityHeaders_AndEnforceAuthRateLimit()
    {
        var healthRes = await _client.GetAsync("/health/live");
        healthRes.StatusCode.Should().Be(HttpStatusCode.OK);
        healthRes.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
        healthRes.Headers.GetValues("X-Frame-Options").Should().Contain("DENY");
        healthRes.Headers.GetValues("Referrer-Policy").Should().Contain("no-referrer");

        using var rateLimitedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "2"
                });
            });
        });

        var limitedClient = rateLimitedFactory.CreateClient();
        var loginPayload = new LoginRequest(TestWebApplicationFactory.AgentEmail, "WrongPassword123!");

        var r1 = await limitedClient.PostAsJsonAsync("/api/v1/auth/login", loginPayload);
        var r2 = await limitedClient.PostAsJsonAsync("/api/v1/auth/login", loginPayload);
        var r3 = await limitedClient.PostAsJsonAsync("/api/v1/auth/login", loginPayload);

        r1.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        r2.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        r3.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    private async Task<string> RegisterAndGetTokenAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterCustomerRequest(email, "CustomerPass123", "Demo Customer", null, null));
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        return auth!.AccessToken;
    }

    private async Task<string> LoginAndGetTokenAsync(string email, string password)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        return auth!.AccessToken;
    }

    private async Task<T> GetAuthorizedAsync<T>(string token, string url)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var res = await _client.SendAsync(req);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<TRes> PostAuthorizedAsync<TReq, TRes>(string token, string url, TReq payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = JsonContent.Create(payload);
        var res = await _client.SendAsync(req);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<TRes>())!;
    }

    private sealed record PriorityResponse(Guid Id, string Name, int SortOrder);
}
