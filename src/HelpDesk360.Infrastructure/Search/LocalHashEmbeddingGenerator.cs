using System.Text.RegularExpressions;
using HelpDesk360.Application.Abstractions;

namespace HelpDesk360.Infrastructure.Search;

/// <summary>
/// Zero-credential deterministic local embedding generator using normalized token/trigram hashing.
/// Swap with an Azure OpenAI embedding adapter in production via configuration.
/// </summary>
public sealed partial class LocalHashEmbeddingGenerator : IEmbeddingGenerator
{
    private const int Dimensions = 64;

    public Task<float[]> GenerateEmbeddingAsync(string text, CancellationToken cancellationToken)
    {
        var vector = new float[Dimensions];
        if (string.IsNullOrWhiteSpace(text))
        {
            return Task.FromResult(vector);
        }

        var tokens = TokenRegex()
            .Matches(text.ToLowerInvariant())
            .Select(m => m.Value)
            .ToList();

        foreach (var token in tokens)
        {
            var bucket = Math.Abs(GetStableHash(token)) % Dimensions;
            vector[bucket] += 1.0f;

            if (token.Length >= 4)
            {
                for (var i = 0; i <= token.Length - 3; i++)
                {
                    var trigram = token.Substring(i, 3);
                    var triBucket = Math.Abs(GetStableHash(trigram)) % Dimensions;
                    vector[triBucket] += 0.35f;
                }
            }
        }

        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        if (norm > 0f)
        {
            for (var i = 0; i < Dimensions; i++)
            {
                vector[i] /= norm;
            }
        }

        return Task.FromResult(vector);
    }

    private static int GetStableHash(string value)
    {
        unchecked
        {
            var hash = (int)2166136261;
            foreach (var ch in value)
            {
                hash = (hash ^ ch) * 16777619;
            }
            return hash;
        }
    }

    [GeneratedRegex(@"[a-z0-9]{2,}")]
    private static partial Regex TokenRegex();
}
