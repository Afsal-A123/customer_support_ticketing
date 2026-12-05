using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Contracts.Auth;
using HelpDesk360.Contracts.Chat;
using HelpDesk360.Contracts.Tickets;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HelpDesk360.IntegrationTests;

public sealed class ChatAndEmailIntegrationTests : IClassFixture<ChatTestWebApplicationFactory>
{
    private readonly ChatTestWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public ChatAndEmailIntegrationTests(ChatTestWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task SignalRChat_ShouldAuthenticateAuthorizePersist_AndConvertToTicket()
    {
        var customer1Token = await RegisterAndGetTokenAsync($"chat1-{Guid.NewGuid():N}@acme.test");
        var customer2Token = await RegisterAndGetTokenAsync($"chat2-{Guid.NewGuid():N}@acme.test");
        var agentToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.AgentEmail,
            TestWebApplicationFactory.AgentPassword);

        // Customer 1 starts a chat session
        var session = await PostAuthorizedAsync<StartChatSessionRequest, ChatSessionDto>(
            customer1Token,
            "/api/v1/chats",
            new StartChatSessionRequest("Need help with API key rotation"));

        // Connect Customer 1 and Agent via SignalR against TestServer handler
        await using var customerHub = BuildHubConnection(customer1Token);
        await using var agentHub = BuildHubConnection(agentToken);
        await using var unauthorizedHub = BuildHubConnection(customer2Token);

        var agentReceived = new TaskCompletionSource<ChatMessageDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        agentHub.On<ChatMessageDto>("ReceiveChatMessage", msg =>
        {
            if (msg.ChatSessionId == session.Id)
            {
                agentReceived.TrySetResult(msg);
            }
        });

        await customerHub.StartAsync();
        await agentHub.StartAsync();
        await unauthorizedHub.StartAsync();

        // Customer 2 must be denied joining Customer 1's chat session
        var joinForbidden = () => unauthorizedHub.InvokeAsync("JoinSession", session.Id);
        await joinForbidden.Should().ThrowAsync<HubException>();

        // Customer 1 and Agent join authorized session
        await customerHub.InvokeAsync("JoinSession", session.Id);
        await agentHub.InvokeAsync("JoinSession", session.Id);

        // Customer sends message via SignalR -> persisted and broadcast to Agent
        var sent = await customerHub.InvokeAsync<ChatMessageDto>("SendMessage", session.Id, "Hello from live chat!");
        sent.Message.Should().Be("Hello from live chat!");

        var broadcast = await agentReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        broadcast.Id.Should().Be(sent.Id);
        broadcast.Message.Should().Be("Hello from live chat!");

        // Agent replies via REST endpoint -> persisted in session history
        var agentReply = await PostAuthorizedAsync<SendChatMessageRequest, ChatMessageDto>(
            agentToken,
            $"/api/v1/chats/{session.Id}/messages",
            new SendChatMessageRequest("Happy to help! Let me check your workspace."));
        agentReply.Message.Should().Contain("Happy to help");

        // Reload persisted chat detail
        var detail = await GetAuthorizedAsync<ChatSessionDetailDto>(customer1Token, $"/api/v1/chats/{session.Id}");
        detail.Messages.Should().HaveCount(2);

        // Convert chat session to a Chat-channel ticket
        var priorities = await GetAuthorizedAsync<List<PriorityResponse>>(customer1Token, "/api/v1/priorities");
        var ticket = await PostAuthorizedAsync<ConvertChatToTicketRequest, TicketDetailDto>(
            agentToken,
            $"/api/v1/chats/{session.Id}/convert-to-ticket",
            new ConvertChatToTicketRequest(priorities[0].Id, "Technical Issue"));

        ticket.Channel.Should().Be("Chat");
        ticket.Description.Should().Contain("Hello from live chat!");
        ticket.Sla.Should().NotBeNull();

        var updatedDetail = await GetAuthorizedAsync<ChatSessionDetailDto>(customer1Token, $"/api/v1/chats/{session.Id}");
        updatedDetail.Session.TicketId.Should().Be(ticket.Id);
        updatedDetail.Session.Status.Should().Be("ConvertedToTicket");
    }

    [Fact]
    public async Task EmailNotificationConsumer_ShouldSendForPublicEvents_AndSkipInternalNotes()
    {
        var customerEmail = $"mail-{Guid.NewGuid():N}@acme.test";
        var customerToken = await RegisterAndGetTokenAsync(customerEmail);
        var agentToken = await LoginAndGetTokenAsync(
            TestWebApplicationFactory.AgentEmail,
            TestWebApplicationFactory.AgentPassword);

        var priorities = await GetAuthorizedAsync<List<PriorityResponse>>(customerToken, "/api/v1/priorities");
        var ticket = await PostAuthorizedAsync<CreateTicketRequest, TicketDetailDto>(
            customerToken,
            "/api/v1/tickets",
            new CreateTicketRequest(
                "Email notification test",
                "Verifying outbox email dispatch for ticket creation and public replies.",
                "General Inquiry",
                priorities[0].Id));

        // Agent adds an internal note (must NOT email customer) and a public reply (MUST email customer)
        await PostAuthorizedAsync<AddReplyRequest, TicketReplyDto>(
            agentToken,
            $"/api/v1/tickets/{ticket.Id}/internal-notes",
            new AddReplyRequest("Secret internal note"));

        await PostAuthorizedAsync<AddReplyRequest, TicketReplyDto>(
            agentToken,
            $"/api/v1/tickets/{ticket.Id}/replies",
            new AddReplyRequest("Public update for customer"));

        using var scope = _factory.Services.CreateScope();
        var processor = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();
        await processor.ProcessPendingAsync(100, CancellationToken.None);

        var sentEmails = _factory.EmailSpy.SentMessages.Where(m => m.TicketId == ticket.Id).ToList();
        sentEmails.Should().Contain(m => m.ToEmail == customerEmail && m.Subject.Contains("Ticket Created"));
        sentEmails.Should().Contain(m => m.ToEmail == customerEmail && m.Subject.Contains("New Reply"));
        sentEmails.Should().NotContain(m => m.PlainTextBody.Contains("Secret internal note"));
    }

    private HubConnection BuildHubConnection(string token)
    {
        return new HubConnectionBuilder()
            .WithUrl(new Uri(_client.BaseAddress!, "/hubs/chat"), options =>
            {
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
            })
            .Build();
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

public sealed class ChatTestWebApplicationFactory : TestWebApplicationFactory
{
    public InMemoryEmailSpy EmailSpy { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailSpy);
        });
    }
}

public sealed class InMemoryEmailSpy : IEmailSender
{
    public ConcurrentBag<EmailNotificationMessage> SentMessages { get; } = [];

    public Task SendAsync(EmailNotificationMessage message, CancellationToken cancellationToken)
    {
        SentMessages.Add(message);
        return Task.CompletedTask;
    }
}
