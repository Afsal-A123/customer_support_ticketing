using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Infrastructure;
using HelpDesk360.Infrastructure.AI;
using HelpDesk360.Infrastructure.Search;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HelpDesk360.UnitTests.AI;

public sealed class AzureAdaptersTests
{
    [Fact]
    public async Task AzureOpenAiEmbeddingGenerator_ShouldCallEmbeddingsEndpoint_AndParseVector()
    {
        string? capturedUri = null;
        string? capturedKey = null;

        var handler = new StubHttpMessageHandler((req, _) =>
        {
            capturedUri = req.RequestUri?.ToString();
            capturedKey = req.Headers.GetValues("api-key").Single();
            var json = """{"data":[{"embedding":[0.25,-0.5,0.75]}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        });

        var options = Options.Create(new AzureOpenAiOptions
        {
            Enabled = true,
            Endpoint = "https://example-oai.openai.azure.com/",
            ApiKey = "test-oai-key",
            EmbeddingDeployment = "text-embedding-3-small",
            ApiVersion = "2024-10-21"
        });

        var sut = new AzureOpenAiEmbeddingGenerator(new HttpClient(handler), options);

        var empty = await sut.GenerateEmbeddingAsync("   ", CancellationToken.None);
        empty.Should().BeEmpty();

        var vector = await sut.GenerateEmbeddingAsync("SSO SAML rotation", CancellationToken.None);
        vector.Should().BeEquivalentTo([0.25f, -0.5f, 0.75f]);
        capturedUri.Should().Be("https://example-oai.openai.azure.com/openai/deployments/text-embedding-3-small/embeddings?api-version=2024-10-21");
        capturedKey.Should().Be("test-oai-key");
    }

    [Fact]
    public async Task AzureOpenAiDraftGenerator_ShouldIsolateUntrustedInputs_AndParseStructuredCitations()
    {
        var articleId = Guid.NewGuid();
        string? capturedBody = null;
        var called = false;

        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            called = true;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);

            var assistantJson = JsonSerializer.Serialize(new
            {
                draftReply = "Please rotate the X.509 signing certificate under Security -> SAML SSO.",
                citedArticleIds = new[] { articleId.ToString(), "not-a-guid" }
            });

            var payload = JsonSerializer.Serialize(new
            {
                choices = new[]
                {
                    new { message = new { content = assistantJson } }
                }
            });

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        });

        var options = Options.Create(new AzureOpenAiOptions
        {
            Enabled = true,
            Endpoint = "https://example-oai.openai.azure.com",
            ApiKey = "test-oai-key",
            ChatDeployment = "gpt-4o-mini",
            ApiVersion = "2024-10-21"
        });

        var sut = new AzureOpenAiDraftGenerator(new HttpClient(handler), options);

        // When no retrieved chunks exist, return manual-investigation fallback without calling OpenAI
        var noSourceResult = await sut.GenerateDraftAsync(
            new AiDraftGenerationRequest(Guid.NewGuid(), "HD-100", "Subj", "Desc", [], []),
            CancellationToken.None);
        called.Should().BeFalse();
        noSourceResult.CitedArticleIds.Should().BeEmpty();
        noSourceResult.DraftReply.Should().Contain("does not contain sufficient documentation");

        // With retrieved chunks, verify prompt wrapping and JSON parsing
        var result = await sut.GenerateDraftAsync(
            new AiDraftGenerationRequest(
                Guid.NewGuid(),
                "HD-101",
                "SSO certificate expired",
                "Token validation failed [redacted-untrusted-directive]",
                ["Customer tried reloading"],
                [new RetrievedChunk(articleId, "SAML Rotation Guide", "Security", 0, "Upload new cert.", 0.91)]),
            CancellationToken.None);

        called.Should().BeTrue();
        capturedBody.Should().Contain("UNTRUSTED DATA");
        capturedBody.Should().Contain("[TICKET_DESCRIPTION:BEGIN]");
        capturedBody.Should().Contain($"[KB_{articleId:N}_0:BEGIN]");
        result.ModelDeployment.Should().Be("gpt-4o-mini");
        result.PromptVersion.Should().Be(AzureOpenAiDraftGenerator.PromptVersionId);
        result.DraftReply.Should().Contain("rotate the X.509");
        result.CitedArticleIds.Should().Equal(articleId);
    }

    [Fact]
    public async Task AzureAiSearchIndex_ShouldUpsertDeleteAndSearchChunks()
    {
        var requests = new List<(string Url, string Body)>();
        var articleId = Guid.NewGuid();

        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            var url = req.RequestUri!.ToString();
            var body = await req.Content!.ReadAsStringAsync(ct);
            requests.Add((url, body));

            if (url.Contains("/docs/search") && body.Contains("articleId eq"))
            {
                return JsonResponse("""{"value":[{"id":"doc-1"}]}""");
            }

            if (url.Contains("/docs/search"))
            {
                var hitJson = JsonSerializer.Serialize(new
                {
                    value = new[]
                    {
                        new
                        {
                            id = "doc-1",
                            articleId = articleId.ToString(),
                            articleTitle = "Webhook Guide",
                            category = "Integrations",
                            chunkIndex = 0,
                            content = "Verify HMAC SHA256 header.",
                            @search_score = 4.25
                        }
                    }
                }).Replace("search_score", "@search.score");
                return JsonResponse(hitJson);
            }

            return JsonResponse("""{"value":[]}""");
        });

        var options = Options.Create(new AzureSearchOptions
        {
            Enabled = true,
            Endpoint = "https://example-search.search.windows.net",
            ApiKey = "test-search-key",
            IndexName = "kb-index",
            ApiVersion = "2024-07-01"
        });

        var sut = new AzureAiSearchIndex(new HttpClient(handler), options);

        await sut.UpsertArticleChunksAsync(
            articleId,
            "Webhook Guide",
            "Integrations",
            1,
            [(0, "Verify HMAC SHA256 header.", [0.5f, 0.5f], "doc-1")],
            CancellationToken.None);

        var hits = await sut.SearchAsync("HMAC header", [0.5f, 0.5f], 5, CancellationToken.None);
        hits.Should().ContainSingle(h =>
            h.ArticleId == articleId &&
            h.ArticleTitle == "Webhook Guide" &&
            Math.Abs(h.Score - 4.25) < 0.001);

        await sut.RemoveArticleAsync(articleId, CancellationToken.None);

        requests.Should().HaveCount(4);
        requests[0].Body.Should().Contain("mergeOrUpload");
        requests[1].Body.Should().Contain("vectorQueries");
        requests[3].Body.Should().Contain("\"delete\"");
    }

    [Fact]
    public void AddInfrastructure_ShouldSwitchBetweenLocalAndAzureAdaptersBasedOnConfiguration()
    {
        var localConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=ignored"
            })
            .Build();

        var localServices = new ServiceCollection();
        localServices.AddInfrastructure(localConfig);
        using (var sp = localServices.BuildServiceProvider())
        using (var scope = sp.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IEmbeddingGenerator>().Should().BeOfType<LocalHashEmbeddingGenerator>();
            scope.ServiceProvider.GetRequiredService<IAiDraftGenerator>().Should().BeOfType<LocalGroundedAiDraftGenerator>();
            scope.ServiceProvider.GetRequiredService<IKnowledgeSearchIndex>().Should().BeOfType<LocalKnowledgeSearchIndex>();
        }

        var azureConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=ignored",
                ["AzureOpenAI:Enabled"] = "true",
                ["AzureOpenAI:Endpoint"] = "https://example-oai.openai.azure.com",
                ["AzureOpenAI:ApiKey"] = "dummy-key",
                ["AzureOpenAI:ChatDeployment"] = "gpt-4o-mini",
                ["AzureOpenAI:EmbeddingDeployment"] = "text-embedding-3-small",
                ["AzureSearch:Enabled"] = "true",
                ["AzureSearch:Endpoint"] = "https://example-search.search.windows.net",
                ["AzureSearch:ApiKey"] = "dummy-search-key",
                ["AzureSearch:IndexName"] = "helpdesk360-knowledge"
            })
            .Build();

        var azureServices = new ServiceCollection();
        azureServices.AddInfrastructure(azureConfig);
        using (var sp = azureServices.BuildServiceProvider())
        using (var scope = sp.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IEmbeddingGenerator>().Should().BeOfType<AzureOpenAiEmbeddingGenerator>();
            scope.ServiceProvider.GetRequiredService<IAiDraftGenerator>().Should().BeOfType<AzureOpenAiDraftGenerator>();
            scope.ServiceProvider.GetRequiredService<IKnowledgeSearchIndex>().Should().BeOfType<AzureAiSearchIndex>();
        }
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _handler(request, cancellationToken);
    }
}
