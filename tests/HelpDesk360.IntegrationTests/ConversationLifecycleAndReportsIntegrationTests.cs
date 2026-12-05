using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using HelpDesk360.Contracts.Auth;
using HelpDesk360.Contracts.Reports;
using HelpDesk360.Contracts.Sla;
using HelpDesk360.Contracts.Tickets;

namespace HelpDesk360.IntegrationTests;

public sealed class ConversationLifecycleAndReportsIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client;

    public ConversationLifecycleAndReportsIntegrationTests(TestWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task ConversationVisibility_SlaLifecycle_Attachments_AndReports_WorkEndToEnd()
    {
        var leadToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.TeamLeadEmail,
            TestWebApplicationFactory.TeamLeadPassword);
        var agentToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.AgentEmail,
            TestWebApplicationFactory.AgentPassword);
        var customerToken = await RegisterAndGetTokenAsync($"conv-{Guid.NewGuid():N}@acme.test");

        var priorities = await GetAuthorizedAsync<List<PriorityResponse>>(customerToken, "/api/v1/priorities");
        var high = priorities.First(p => p.Name == "High");

        // 1. Customer creates ticket
        var created = await PostAuthorizedAsync<CreateTicketRequest, TicketDetailDto>(
            customerToken,
            "/api/v1/tickets",
            new CreateTicketRequest(
                "SSO login redirect loop",
                "After SAML callback, users are redirected back to /login endlessly.",
                "Account Access",
                high.Id));

        // 2. Customer cannot post internal note
        var forbiddenNoteRes = await PostRawAuthorizedAsync(
            customerToken,
            $"/api/v1/tickets/{created.Id}/internal-notes",
            new AddReplyRequest("Customer trying internal note"));
        forbiddenNoteRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3. Agent posts an internal note -> FirstRespondedAtUtc remains null
        var internalNote = await PostAuthorizedAsync<AddReplyRequest, TicketReplyDto>(
            agentToken,
            $"/api/v1/tickets/{created.Id}/internal-notes",
            new AddReplyRequest("Checking IDP metadata logs internally."));
        internalNote.Visibility.Should().Be("Internal");

        var afterInternal = await GetAuthorizedAsync<TicketDetailDto>(agentToken, $"/api/v1/tickets/{created.Id}");
        afterInternal.Sla!.FirstRespondedAtUtc.Should().BeNull();

        // 4. Agent posts a public reply -> completes first-response SLA
        var publicReply = await PostAuthorizedAsync<AddReplyRequest, TicketReplyDto>(
            agentToken,
            $"/api/v1/tickets/{created.Id}/replies",
            new AddReplyRequest("We identified a clock-skew issue and applied a fix. Please verify."));
        publicReply.Visibility.Should().Be("Public");

        var afterPublic = await GetAuthorizedAsync<TicketDetailDto>(agentToken, $"/api/v1/tickets/{created.Id}");
        afterPublic.Sla!.FirstRespondedAtUtc.Should().NotBeNull();
        afterPublic.Status.Should().Be("InProgress");

        // 5. Customer sees only Public reply, Agent sees both Internal + Public
        var customerReplies = await GetAuthorizedAsync<List<TicketReplyDto>>(
            customerToken,
            $"/api/v1/tickets/{created.Id}/replies");
        customerReplies.Should().ContainSingle(r => r.Visibility == "Public");

        var agentReplies = await GetAuthorizedAsync<List<TicketReplyDto>>(
            agentToken,
            $"/api/v1/tickets/{created.Id}/replies");
        agentReplies.Should().HaveCount(2);

        // 6. Upload valid attachment and reject invalid extension
        using var invalidForm = new MultipartFormDataContent();
        invalidForm.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("bad")), "file", "bad.exe");
        using var invalidUploadReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tickets/{created.Id}/attachments")
        {
            Content = invalidForm
        };
        invalidUploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var invalidUploadRes = await _client.SendAsync(invalidUploadReq);
        invalidUploadRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var validForm = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes("SAML trace line 1\n"));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        validForm.Add(fileContent, "file", "saml-trace.txt");
        using var validUploadReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tickets/{created.Id}/attachments")
        {
            Content = validForm
        };
        validUploadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var validUploadRes = await _client.SendAsync(validUploadReq);
        validUploadRes.StatusCode.Should().Be(HttpStatusCode.Created);
        var uploaded = await validUploadRes.Content.ReadFromJsonAsync<TicketAttachmentDto>();

        using var downloadReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/v1/tickets/{created.Id}/attachments/{uploaded!.Id}");
        downloadReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var downloadRes = await _client.SendAsync(downloadReq);
        downloadRes.StatusCode.Should().Be(HttpStatusCode.OK);
        (await downloadRes.Content.ReadAsStringAsync()).Should().Contain("SAML trace line 1");

        // 7. WaitingForCustomer -> Resolve -> Reopen
        var paused = await PatchAuthorizedAsync<UpdateTicketStatusRequest, TicketDetailDto>(
            agentToken,
            $"/api/v1/tickets/{created.Id}/status",
            new UpdateTicketStatusRequest("WaitingForCustomer", "Awaiting customer confirmation"));
        paused.Status.Should().Be("WaitingForCustomer");

        var resolved = await PostAuthorizedAsync<object, TicketDetailDto>(
            agentToken,
            $"/api/v1/tickets/{created.Id}/resolve",
            new { });
        resolved.Status.Should().Be("Resolved");
        resolved.ResolvedAtUtc.Should().NotBeNull();

        var reopened = await PostAuthorizedAsync<ReopenTicketRequest, TicketDetailDto>(
            customerToken,
            $"/api/v1/tickets/{created.Id}/reopen",
            new ReopenTicketRequest("Issue recurred in staging"));
        reopened.Status.Should().Be("Reopened");
        reopened.ResolvedAtUtc.Should().BeNull();

        // 8. TeamLead reports and SLA policy update
        var dashboard = await GetAuthorizedAsync<DashboardReportDto>(leadToken, "/api/v1/reports/dashboard");
        dashboard.TotalTickets.Should().BeGreaterThanOrEqualTo(1);

        var performance = await GetAuthorizedAsync<List<AgentPerformanceDto>>(
            leadToken,
            "/api/v1/reports/agent-performance");
        performance.Should().NotBeEmpty();

        var policies = await GetAuthorizedAsync<List<SlaPolicyDto>>(leadToken, "/api/v1/sla-policies");
        var lowPolicy = policies.First(p => p.PriorityName == "Low");
        var updatedPolicy = await PutAuthorizedAsync<UpdateSlaPolicyRequest, SlaPolicyDto>(
            leadToken,
            $"/api/v1/sla-policies/{lowPolicy.Id}",
            new UpdateSlaPolicyRequest(180, 1440, 45, true));
        updatedPolicy.FirstResponseMinutes.Should().Be(180);

        // SupportAgent cannot access TeamLead reports
        using var forbiddenReportReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/reports/dashboard");
        forbiddenReportReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", agentToken);
        var forbiddenReportRes = await _client.SendAsync(forbiddenReportReq);
        forbiddenReportRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);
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

    private async Task<TRes> PatchAuthorizedAsync<TReq, TRes>(string token, string url, TReq payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Patch, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = JsonContent.Create(payload);
        var res = await _client.SendAsync(req);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<TRes>())!;
    }

    private async Task<TRes> PutAuthorizedAsync<TReq, TRes>(string token, string url, TReq payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = JsonContent.Create(payload);
        var res = await _client.SendAsync(req);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<TRes>())!;
    }

    private sealed record PriorityResponse(Guid Id, string Name, int SortOrder);
}
