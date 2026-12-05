using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Contracts.Auth;
using HelpDesk360.Contracts.Tickets;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Infrastructure.Messaging;
using HelpDesk360.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace HelpDesk360.IntegrationTests;

public sealed class MessagingAndDurableSlaIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public MessagingAndDurableSlaIntegrationTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task OutboxAndConsumers_ShouldPublishIdempotently_AndDeadLetterAfterMaxRetries()
    {
        var customerToken = await RegisterAndGetTokenAsync($"outbox-{Guid.NewGuid():N}@acme.test");
        var priorities = await GetAuthorizedAsync<List<PriorityResponse>>(customerToken, "/api/v1/priorities");

        var created = await PostAuthorizedAsync<CreateTicketRequest, TicketDetailDto>(
            customerToken,
            "/api/v1/tickets",
            new CreateTicketRequest(
                "Outbox idempotency test",
                "Verifying outbox publishing and processed event deduplication.",
                "Technical Issue",
                priorities[0].Id));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var outboxProcessor = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();
        var consumers = scope.ServiceProvider.GetServices<IIntegrationEventConsumer>().ToList();

        var processedCount = await outboxProcessor.ProcessPendingAsync(100, CancellationToken.None);
        processedCount.Should().BeGreaterThanOrEqualTo(1);

        var outboxRow = await db.OutboxMessages
            .AsNoTracking()
            .FirstAsync(m => m.PayloadJson.Contains(created.Id.ToString()));
        outboxRow.ProcessedAtUtc.Should().NotBeNull();

        // Deliver the exact same event again to consumer -> must remain single row in ProcessedEvents
        var envelope = new OutboxEnvelope(
            outboxRow.EventId,
            outboxRow.SchemaVersion,
            outboxRow.CorrelationId,
            outboxRow.CausationId,
            outboxRow.EventType,
            outboxRow.PayloadJson,
            outboxRow.CreatedAtUtc);

        await consumers[0].HandleAsync(envelope, CancellationToken.None);

        var processedRows = await db.ProcessedEvents
            .AsNoTracking()
            .CountAsync(e => e.EventId == outboxRow.EventId && e.ConsumerName == consumers[0].ConsumerName);
        processedRows.Should().Be(1);

        // Verify retry + dead-lettering with a failing publisher
        var failingMessage = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventId = Guid.NewGuid(),
            EventType = "FailingTestEvent",
            PayloadJson = "{}"
        };
        db.OutboxMessages.Add(failingMessage);
        await db.SaveChangesAsync();

        var failingProcessor = new OutboxProcessor(
            db,
            new AlwaysFailingPublisher(),
            TimeProvider.System,
            NullLogger<OutboxProcessor>.Instance);

        for (var i = 0; i < OutboxProcessor.MaxRetries; i++)
        {
            await failingProcessor.ProcessPendingAsync(10, CancellationToken.None);
        }

        var deadLettered = await db.OutboxMessages.AsNoTracking().FirstAsync(m => m.Id == failingMessage.Id);
        deadLettered.RetryCount.Should().Be(OutboxProcessor.MaxRetries);
        deadLettered.DeadLetteredAtUtc.Should().NotBeNull();
        deadLettered.LastError.Should().Contain("Simulated transport outage");
    }

    [Fact]
    public async Task SlaEscalation_ShouldEmitNearingBreachAndBreach_AndSkipResolvedOrSupersededTickets()
    {
        var leadToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.TeamLeadEmail,
            TestWebApplicationFactory.TeamLeadPassword);
        var agentToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.AgentEmail,
            TestWebApplicationFactory.AgentPassword);
        var customerToken = await RegisterAndGetTokenAsync($"sla-clock-{Guid.NewGuid():N}@acme.test");
        var priorities = await GetAuthorizedAsync<List<PriorityResponse>>(customerToken, "/api/v1/priorities");
        var critical = priorities.First(p => p.Name == "Critical"); // 15m response, 120m resolution, 5m warning

        // Ticket 1: remains unresolved and enters nearing-breach window
        var atRiskTicket = await PostAuthorizedAsync<CreateTicketRequest, TicketDetailDto>(
            customerToken,
            "/api/v1/tickets",
            new CreateTicketRequest(
                "Payment gateway timeout",
                "Critical checkout failure requiring timely escalation.",
                "Billing & Payments",
                critical.Id));

        // Ticket 2: resolved before SLA check -> must NOT receive stale warning even if due date passes
        var resolvedTicket = await PostAuthorizedAsync<CreateTicketRequest, TicketDetailDto>(
            customerToken,
            "/api/v1/tickets",
            new CreateTicketRequest(
                "Resolved before warning",
                "Resolved promptly so no stale SLA warning should ever fire.",
                "Billing & Payments",
                critical.Id));

        var resolveRes = await PostRawAuthorizedAsync(
            agentToken,
            $"/api/v1/tickets/{resolvedTicket.Id}/resolve",
            new { });
        resolveRes.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var escalationService = scope.ServiceProvider.GetRequiredService<ISlaEscalationService>();

            var atRiskSla = await db.TicketSlaInstances.FirstAsync(s => s.TicketId == atRiskTicket.Id);
            // Put ResponseDueAtUtc 2 minutes in the future (inside 5-minute warning window)
            atRiskSla.ResponseDueAtUtc = DateTimeOffset.UtcNow.AddMinutes(2);

            var resolvedSla = await db.TicketSlaInstances.FirstAsync(s => s.TicketId == resolvedTicket.Id);
            resolvedSla.ResponseDueAtUtc = DateTimeOffset.UtcNow.AddMinutes(2);
            await db.SaveChangesAsync();

            // Superseded workflow version must be skipped
            var skippedSuperseded = await escalationService.EvaluateNearingBreachAsync(
                atRiskTicket.Id,
                expectedWorkflowVersion: 99,
                "FirstResponse",
                Guid.NewGuid(),
                CancellationToken.None);
            skippedSuperseded.Should().BeFalse();

            // Resolved ticket must NOT receive stale warning
            var skippedResolved = await escalationService.EvaluateNearingBreachAsync(
                resolvedTicket.Id,
                expectedWorkflowVersion: 1,
                "FirstResponse",
                Guid.NewGuid(),
                CancellationToken.None);
            skippedResolved.Should().BeFalse();

            // Active at-risk ticket emits NearingBreach once (second call is idempotent)
            var warned1 = await escalationService.EvaluateNearingBreachAsync(
                atRiskTicket.Id,
                expectedWorkflowVersion: 1,
                "FirstResponse",
                Guid.NewGuid(),
                CancellationToken.None);
            var warned2 = await escalationService.EvaluateNearingBreachAsync(
                atRiskTicket.Id,
                expectedWorkflowVersion: 1,
                "FirstResponse",
                Guid.NewGuid(),
                CancellationToken.None);

            warned1.Should().BeTrue();
            warned2.Should().BeFalse();

            // Move deadline into the past -> EvaluateBreachAsync marks IsResponseBreached
            atRiskSla.ResponseDueAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();

            var breached = await escalationService.EvaluateBreachAsync(
                atRiskTicket.Id,
                expectedWorkflowVersion: 1,
                "FirstResponse",
                Guid.NewGuid(),
                CancellationToken.None);
            breached.Should().BeTrue();

            var updatedSla = await db.TicketSlaInstances.AsNoTracking().FirstAsync(s => s.TicketId == atRiskTicket.Id);
            updatedSla.IsResponseBreached.Should().BeTrue();
        }

        // Team Lead views and acknowledges escalation via API
        var escalations = await GetAuthorizedAsync<List<TicketEscalationDto>>(
            leadToken,
            "/api/v1/escalations?unacknowledgedOnly=true");
        var targetEsc = escalations.First(e => e.TicketId == atRiskTicket.Id && e.EscalationType == "NearingBreach");

        var ackRes = await PostRawAuthorizedAsync(
            leadToken,
            $"/api/v1/escalations/{targetEsc.Id}/acknowledge",
            new { });
        ackRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var acked = await ackRes.Content.ReadFromJsonAsync<TicketEscalationDto>();
        acked!.AcknowledgedAtUtc.Should().NotBeNull();
    }

    private sealed class AlwaysFailingPublisher : IEventBusPublisher
    {
        public Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Simulated transport outage");
    }

    private async Task<string> RegisterAndGetTokenAsync(string email)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new RegisterCustomerRequest(email, "CustomerPass123", "Test Customer", null, null));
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

    private async Task<HttpResponseMessage> PostRawAuthorizedAsync<TReq>(string token, string url, TReq payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = JsonContent.Create(payload);
        return await _client.SendAsync(req);
    }

    private async Task<TRes> PostAuthorizedAsync<TReq, TRes>(string token, string url, TReq payload)
    {
        var res = await PostRawAuthorizedAsync(token, url, payload);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<TRes>())!;
    }

    private sealed record PriorityResponse(Guid Id, string Name, int SortOrder);
}
