using System.Net.Http.Json;
using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Infrastructure.AI;
using Microsoft.Extensions.Options;

namespace HelpDesk360.Infrastructure.Search;

/// <summary>
/// Azure OpenAI REST embedding adapter activated only when AzureOpenAI settings are enabled.
/// </summary>
public sealed class AzureOpenAiEmbeddingGenerator : IEmbeddingGenerator
{
    private readonly HttpClient _httpClient;
    private readonly AzureOpenAiOptions _options;

    public AzureOpenAiEmbeddingGenerator(
        HttpClient httpClient,
        IOptions<AzureOpenAiOptions> options)
    {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public async Task<float[]> GenerateEmbeddingAsync(string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        if (!_options.IsEmbeddingConfigured)
        {
            throw new InvalidOperationException("AzureOpenAI embedding settings are not configured.");
        }

        var baseUri = _options.Endpoint.TrimEnd('/');
        var url = $"{baseUri}/openai/deployments/{Uri.EscapeDataString(_options.EmbeddingDeployment)}/embeddings?api-version={Uri.EscapeDataString(_options.ApiVersion)}";

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("api-key", _options.ApiKey);
        request.Content = JsonContent.Create(new { input = text });

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);

        var dataElement = document.RootElement.GetProperty("data");
        if (dataElement.GetArrayLength() == 0)
        {
            return [];
        }

        var embeddingElement = dataElement[0].GetProperty("embedding");
        var vector = new float[embeddingElement.GetArrayLength()];
        var index = 0;
        foreach (var item in embeddingElement.EnumerateArray())
        {
            vector[index++] = item.GetSingle();
        }

        return vector;
    }
}
