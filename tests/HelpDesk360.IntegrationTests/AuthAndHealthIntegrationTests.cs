using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using HelpDesk360.Contracts.Auth;
using HelpDesk360.Contracts.Common;

namespace HelpDesk360.IntegrationTests;

public sealed class AuthAndHealthIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client;

    public AuthAndHealthIntegrationTests(TestWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task HealthEndpoints_ShouldReturnHealthy()
    {
        var healthResponse = await _client.GetAsync("/health");
        var liveResponse = await _client.GetAsync("/health/live");

        healthResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        liveResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await healthResponse.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("status").GetString().Should().Be("Healthy");
    }

    [Fact]
    public async Task RegisterLoginAndProfile_ShouldSucceed_ForNewCustomer()
    {
        var email = $"customer-{Guid.NewGuid():N}@acme.test";
        var registerRequest = new RegisterCustomerRequest(
            email,
            "CustomerPass123",
            "Jane Customer",
            "Acme Inc",
            "+1-555-0199");

        var registerResponse = await _client.PostAsJsonAsync("/api/v1/auth/register", registerRequest);
        registerResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>();
        auth.Should().NotBeNull();
        auth!.AccessToken.Should().NotBeNullOrWhiteSpace();
        auth.User.Email.Should().Be(email);
        auth.User.Roles.Should().ContainSingle(RoleNames.Customer);
        auth.User.CustomerId.Should().NotBeNull();

        // Duplicate registration must return 409 Conflict
        var duplicateResponse = await _client.PostAsJsonAsync("/api/v1/auth/register", registerRequest);
        duplicateResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Login with valid credentials
        var loginResponse = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(email, "CustomerPass123"));
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var loginAuth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>();
        loginAuth.Should().NotBeNull();

        // Unauthenticated request to /users/me must fail with 401
        var unauthMe = await _client.GetAsync("/api/v1/users/me");
        unauthMe.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Authenticated request to /users/me succeeds
        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", loginAuth!.AccessToken);
        var meResponse = await _client.SendAsync(meRequest);
        meResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var profile = await meResponse.Content.ReadFromJsonAsync<UserProfileDto>();
        profile.Should().NotBeNull();
        profile!.Email.Should().Be(email);
        profile.CustomerId.Should().Be(auth.User.CustomerId);
    }

    [Fact]
    public async Task Login_WithInvalidPassword_ShouldReturnUnauthorized()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new LoginRequest(TestWebApplicationFactory.TeamLeadEmail, "WrongPassword999"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RoleBasedAuthorization_ShouldEnforceTeamLeadOnlyOnSlaPolicies()
    {
        var customerToken = await RegisterAndGetTokenAsync($"cust-{Guid.NewGuid():N}@acme.test");
        var agentToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.AgentEmail,
            TestWebApplicationFactory.AgentPassword);
        var leadToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.TeamLeadEmail,
            TestWebApplicationFactory.TeamLeadPassword);

        // Priorities endpoint is accessible to any authenticated user
        using var customerPrioritiesReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/priorities");
        customerPrioritiesReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var customerPrioritiesRes = await _client.SendAsync(customerPrioritiesReq);
        customerPrioritiesRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // SLA policies endpoint must deny Customer and SupportAgent, allow TeamLead
        using var customerSlaReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/sla-policies");
        customerSlaReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", customerToken);
        var customerSlaRes = await _client.SendAsync(customerSlaReq);
        customerSlaRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var agentSlaReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/sla-policies");
        agentSlaReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", agentToken);
        var agentSlaRes = await _client.SendAsync(agentSlaReq);
        agentSlaRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var leadSlaReq = new HttpRequestMessage(HttpMethod.Get, "/api/v1/sla-policies");
        leadSlaReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", leadToken);
        var leadSlaRes = await _client.SendAsync(leadSlaReq);
        leadSlaRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var policies = await leadSlaRes.Content.ReadFromJsonAsync<JsonElement[]>();
        policies.Should().NotBeNull();
        policies!.Should().HaveCount(4);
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
}
