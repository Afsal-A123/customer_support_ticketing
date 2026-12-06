using System.Net.Http.Json;
using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Infrastructure.AI;
using Microsoft.Extensions.Options;

namespace HelpDesk360.Infrastructure.Search;

/// <summary>
/// Azure AI Search hybrid lexical + vector retrieval adapter for published KB chunks.
/// </summary>
public sealed class AzureAiSearchIndex : IKnowledgeSearchIndex
{
    private readonly HttpClient _httpClient;
    private readonly AzureSearchOptions _options;

    public AzureAiSearchIndex(
        HttpClient httpClient,
        IOptions<AzureSearchOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public async Task UpsertArticleChunksAsync(
        Guid articleId,
        string title,
        string category,
        int articleVersion,
        IReadOnlyList<(int ChunkIndex, string Content, float[] Embedding, string SearchDocumentId)> chunks,
        CancellationToken cancellationToken)
    {
        if (chunks.Count == 0)
        {
            return;
        }

        EnsureConfigured();

        var documents = chunks.Select(c => new Dictionary<string, object?>
        {
            ["@search.action"] = "mergeOrUpload",
            ["id"] = c.SearchDocumentId,
            ["articleId"] = articleId.ToString(),
            ["articleTitle"] = title,
            ["category"] = category,
            ["chunkIndex"] = c.ChunkIndex,
            ["content"] = c.Content,
            ["contentVector"] = c.Embedding,
            ["articleVersion"] = articleVersion
        }).ToList();

        var url = BuildIndexUrl("/docs/index");
        using var request = CreateAuthorizedRequest(HttpMethod.Post, url, new { value = documents });
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task RemoveArticleAsync(Guid articleId, CancellationToken cancellationToken)
    {
        EnsureConfigured();

        var searchUrl = BuildIndexUrl("/docs/search");
        using var findRequest = CreateAuthorizedRequest(HttpMethod.Post, searchUrl, new
        {
            filter = $"articleId eq '{articleId}'",
            select = "id",
            top = 1000
        });

        using var findResponse = await _httpClient.SendAsync(findRequest, cancellationToken);
        findResponse.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(
            await findResponse.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        var deletions = new List<Dictionary<string, object>>();
        if (doc.RootElement.TryGetProperty("value", out var values))
        {
            foreach (var item in values.EnumerateArray())
            {
                if (item.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String)
                {
                    deletions.Add(new Dictionary<string, object>
                    {
                        ["@search.action"] = "delete",
                        ["id"] = idProp.GetString()!
                    });
                }
            }
        }

        if (deletions.Count == 0)
        {
            return;
        }

        var indexUrl = BuildIndexUrl("/docs/index");
        using var deleteRequest = CreateAuthorizedRequest(HttpMethod.Post, indexUrl, new { value = deletions });
        using var deleteResponse = await _httpClient.SendAsync(deleteRequest, cancellationToken);
        deleteResponse.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(
        string queryText,
        float[] queryVector,
        int topK,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(queryText))
        {
            return [];
        }

        EnsureConfigured();

        var payload = new Dictionary<string, object?>
        {
            ["search"] = queryText,
            ["top"] = topK,
            ["select"] = "id,articleId,articleTitle,category,chunkIndex,content"
        };

        if (queryVector.Length > 0)
        {
            payload["vectorQueries"] = new object[]
            {
                new
                {
                    kind = "vector",
                    vector = queryVector,
                    fields = "contentVector",
                    k = topK
                }
            };
        }

        var url = BuildIndexUrl("/docs/search");
        using var request = CreateAuthorizedRequest(HttpMethod.Post, url, payload);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var doc = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        var results = new List<RetrievedChunk>();
        if (!doc.RootElement.TryGetProperty("value", out var items))
        {
            return results;
        }

        foreach (var item in items.EnumerateArray())
        {
            var articleIdText = item.TryGetProperty("articleId", out var aid) ? aid.GetString() : null;
            if (!Guid.TryParse(articleIdText, out var articleId))
            {
                continue;
            }

            var title = item.TryGetProperty("articleTitle", out var t) ? t.GetString() ?? string.Empty : string.Empty;
            var category = item.TryGetProperty("category", out var c) ? c.GetString() ?? string.Empty : string.Empty;
            var chunkIndex = item.TryGetProperty("chunkIndex", out var idx) ? idx.GetInt32() : 0;
            var content = item.TryGetProperty("content", out var cnt) ? cnt.GetString() ?? string.Empty : string.Empty;
            var score = item.TryGetProperty("@search.score", out var scr) ? scr.GetDouble() : 0.0;

            results.Add(new RetrievedChunk(articleId, title, category, chunkIndex, content, score));
        }

        return results;
    }

    private void EnsureConfigured()
    {
        if (!_options.IsConfigured)
        {
            throw new InvalidOperationException("AzureSearch settings are not configured.");
        }
    }

    private string BuildIndexUrl(string suffix)
    {
        var baseUri = _options.Endpoint.TrimEnd('/');
        return $"{baseUri}/indexes/{Uri.EscapeDataString(_options.IndexName)}{suffix}?api-version={Uri.EscapeDataString(_options.ApiVersion)}";
    }

    private HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string url, object body)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Add("api-key", _options.ApiKey);
        request.Content = JsonContent.Create(body);
        return request;
    }
}
