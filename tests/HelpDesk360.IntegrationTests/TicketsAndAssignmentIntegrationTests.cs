using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using HelpDesk360.Contracts.Auth;
using HelpDesk360.Contracts.Teams;
using HelpDesk360.Contracts.Tickets;

namespace HelpDesk360.IntegrationTests;

public sealed class TicketsAndAssignmentIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client;

    public TicketsAndAssignmentIntegrationTests(TestWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task CustomerCanCreateTicket_GetsSlaAndRoundRobinAssignment_AndOtherCustomerIsForbidden()
    {
        var leadToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.TeamLeadEmail,
            TestWebApplicationFactory.TeamLeadPassword);

        // Provision a second agent so round-robin rotates across 2 agents
        var teams = await GetAuthorizedAsync<List<TeamDto>>(leadToken, "/api/v1/teams");
        teams.Should().NotBeEmpty();
        var teamId = teams[0].Id;

        var secondAgentEmail = $"agent2-{Guid.NewGuid():N}@helpdesk360.test";
        var secondAgent = await PostAuthorizedAsync<ProvisionAgentRequest, AgentDto>(
            leadToken,
            $"/api/v1/teams/{teamId}/agents",
            new ProvisionAgentRequest(secondAgentEmail, "AgentTwo123", "Second Agent", 10));

        // Register two separate customers
        var customer1Token = await RegisterAndGetTokenAsync($"c1-{Guid.NewGuid():N}@acme.test");
        var customer2Token = await RegisterAndGetTokenAsync($"c2-{Guid.NewGuid():N}@acme.test");

        var priorities = await GetAuthorizedAsync<List<PriorityResponse>>(customer1Token, "/api/v1/priorities");
        var critical = priorities.First(p => p.Name == "Critical");

        // Customer 1 creates 2 tickets concurrently -> both get unique numbers, SLAs, and rotate across agents
        var req1 = new CreateTicketRequest(
            "Payment deducted but transaction failed",
            "Card was charged 150 USD at checkout but the order shows failed.",
            "Billing & Payments",
            critical.Id,
            "Web");

        var req2 = new CreateTicketRequest(
            "Unable to download invoice PDF",
            "Clicking download invoice returns a 500 error in customer portal.",
            "Billing & Payments",
            critical.Id,
            "Web");

        var createTask1 = PostRawAuthorizedAsync(customer1Token, "/api/v1/tickets", req1);
        var createTask2 = PostRawAuthorizedAsync(customer1Token, "/api/v1/tickets", req2);
        var createResponses = await Task.WhenAll(createTask1, createTask2);

        createResponses[0].StatusCode.Should().Be(HttpStatusCode.Created);
        createResponses[1].StatusCode.Should().Be(HttpStatusCode.Created);

        var ticket1 = await createResponses[0].Content.ReadFromJsonAsync<TicketDetailDto>();
        var ticket2 = await createResponses[1].Content.ReadFromJsonAsync<TicketDetailDto>();

        ticket1.Should().NotBeNull();
        ticket2.Should().NotBeNull();
        ticket1!.TicketNumber.Should().StartWith("HD-");
        ticket2!.TicketNumber.Should().StartWith("HD-");
        ticket1.TicketNumber.Should().NotBe(ticket2.TicketNumber);

        // Critical SLA: 15 min first response, 120 min resolution
        ticket1.Sla.Should().NotBeNull();
        (ticket1.Sla!.ResponseDueAtUtc - ticket1.CreatedAtUtc).TotalMinutes.Should().BeApproximately(15, 0.1);
        (ticket1.Sla.ResolutionDueAtUtc - ticket1.CreatedAtUtc).TotalMinutes.Should().BeApproximately(120, 0.1);

        // Round-robin rotated between the two available agents
        ticket1.AssignedAgentId.Should().NotBeNull();
        ticket2.AssignedAgentId.Should().NotBeNull();
        ticket1.AssignedAgentId!.Value.Should().NotBe(ticket2.AssignedAgentId!.Value);

        // Customer 1 sees both in /tickets/mine; Customer 2 sees 0 and receives 403 on Customer 1's ticket
        var c1Mine = await GetAuthorizedAsync<PagedResultDto<TicketSummaryDto>>(customer1Token, "/api/v1/tickets/mine");
        c1Mine.Items.Should().HaveCount(2);

        var c2Mine = await GetAuthorizedAsync<PagedResultDto<TicketSummaryDto>>(customer2Token, "/api/v1/tickets/mine");
        c2Mine.Items.Should().BeEmpty();

        using var forbiddenGetReq = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/tickets/{ticket1.Id}");
        forbiddenGetReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customer2Token);
        var forbiddenRes = await _client.SendAsync(forbiddenGetReq);
        forbiddenRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Team Lead reassigns ticket1 to secondAgent explicitly
        var reassigned = await PostAuthorizedAsync<AssignTicketRequest, TicketDetailDto>(
            leadToken,
            $"/api/v1/tickets/{ticket1.Id}/assignments",
            new AssignTicketRequest(secondAgent.Id, "Load balancing across agents"));

        reassigned.AssignedAgentId.Should().Be(secondAgent.Id);
        reassigned.AssignmentHistory.Should().HaveCount(2);
        reassigned.AssignmentHistory[0].UnassignedAtUtc.Should().NotBeNull();
        reassigned.AssignmentHistory[1].UnassignedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task TicketCreation_WhenNoAgentAvailable_ShouldLeaveUnassignedAndVisibleInUnassignedQueue()
    {
        var leadToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.TeamLeadEmail,
            TestWebApplicationFactory.TeamLeadPassword);

        var teams = await GetAuthorizedAsync<List<TeamDto>>(leadToken, "/api/v1/teams");
        var teamId = teams[0].Id;
        var agents = await GetAuthorizedAsync<List<AgentDto>>(leadToken, $"/api/v1/teams/{teamId}/agents");

        // Mark all agents unavailable
        foreach (var agent in agents)
        {
            using var patchReq = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/agents/{agent.Id}");
            patchReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", leadToken);
            patchReq.Content = JsonContent.Create(new UpdateAgentRequest(false, null));
            var patchRes = await _client.SendAsync(patchReq);
            patchRes.EnsureSuccessStatusCode();
        }

        try
        {
            var customerToken = await RegisterAndGetTokenAsync($"unassigned-{Guid.NewGuid():N}@acme.test");
            var priorities = await GetAuthorizedAsync<List<PriorityResponse>>(customerToken, "/api/v1/priorities");

            var createRes = await PostRawAuthorizedAsync(
                customerToken,
                "/api/v1/tickets",
                new CreateTicketRequest(
                    "Unassigned queue fallback test",
                    "Testing ticket routing when no agents are marked available.",
                    "Technical Issue",
                    priorities[0].Id));

            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var created = await createRes.Content.ReadFromJsonAsync<TicketDetailDto>();
            created!.AssignedAgentId.Should().BeNull();
            created.Status.Should().Be("Open");

            var unassignedQueue = await GetAuthorizedAsync<PagedResultDto<TicketSummaryDto>>(
                leadToken,
                "/api/v1/tickets?unassignedOnly=true");
            unassignedQueue.Items.Should().Contain(t => t.Id == created.Id);
        }
        finally
        {
            // Restore agent availability so other tests are unaffected
            foreach (var agent in agents)
            {
                using var restoreReq = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/agents/{agent.Id}");
                restoreReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", leadToken);
                restoreReq.Content = JsonContent.Create(new UpdateAgentRequest(true, null));
                await _client.SendAsync(restoreReq);
            }
        }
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

    private sealed record PagedResultDto<T>(
        List<T> Items,
        int Page,
        int PageSize,
        int TotalCount,
        int TotalPages);
}
