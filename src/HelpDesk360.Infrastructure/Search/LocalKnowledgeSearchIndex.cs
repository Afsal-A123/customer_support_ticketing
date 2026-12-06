using System.Text.Json;
using System.Text.RegularExpressions;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using HelpDesk360.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.Infrastructure.Search;

/// <summary>
/// Local hybrid lexical + cosine-vector search index backed by KnowledgeArticleChunks.
/// Replaceable with Azure AI Search via IKnowledgeSearchIndex.
/// </summary>
public sealed partial class LocalKnowledgeSearchIndex : IKnowledgeSearchIndex
{
    private const double MinRelevanceScore = 0.08;

    private readonly AppDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public LocalKnowledgeSearchIndex(AppDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    public async Task UpsertArticleChunksAsync(
        Guid articleId,
        string title,
        string category,
        int articleVersion,
        IReadOnlyList<(int ChunkIndex, string Content, float[] Embedding, string SearchDocumentId)> chunks,
        CancellationToken cancellationToken)
    {
        var existing = await _dbContext.KnowledgeArticleChunks
            .Where(c => c.ArticleId == articleId)
            .ToListAsync(cancellationToken);

        if (existing.Count > 0)
        {
            _dbContext.KnowledgeArticleChunks.RemoveRange(existing);
        }

        var now = _timeProvider.GetUtcNow();
        foreach (var chunk in chunks)
        {
            _dbContext.KnowledgeArticleChunks.Add(new KnowledgeArticleChunk
            {
                Id = Guid.NewGuid(),
                ArticleId = articleId,
                ChunkIndex = chunk.ChunkIndex,
                Content = chunk.Content,
                SearchDocumentId = chunk.SearchDocumentId,
                EmbeddingJson = JsonSerializer.Serialize(chunk.Embedding),
                ArticleVersion = articleVersion,
                CreatedAtUtc = now
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveArticleAsync(Guid articleId, CancellationToken cancellationToken)
    {
        var existing = await _dbContext.KnowledgeArticleChunks
            .Where(c => c.ArticleId == articleId)
            .ToListAsync(cancellationToken);

        if (existing.Count > 0)
        {
            _dbContext.KnowledgeArticleChunks.RemoveRange(existing);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<IReadOnlyList<RetrievedChunk>> SearchAsync(
        string queryText,
        float[] queryVector,
        int topK,
        CancellationToken cancellationToken)
    {
        var queryTokens = Tokenize(queryText);
        if (queryTokens.Count == 0)
        {
            return [];
        }

        var publishedChunks = await _dbContext.KnowledgeArticleChunks
            .AsNoTracking()
            .Where(c => c.Article != null && c.Article.Status == KnowledgeArticleStatus.Published)
            .Select(c => new
            {
                c.ArticleId,
                ArticleTitle = c.Article!.Title,
                ArticleCategory = c.Article.Category,
                c.ChunkIndex,
                c.Content,
                c.EmbeddingJson
            })
            .ToListAsync(cancellationToken);

        var scored = new List<RetrievedChunk>();

        foreach (var chunk in publishedChunks)
        {
            var chunkTokens = Tokenize($"{chunk.ArticleTitle} {chunk.ArticleCategory} {chunk.Content}");
            var overlapCount = queryTokens.Count(t => chunkTokens.Contains(t));
            var lexicalScore = (double)overlapCount / queryTokens.Count;

            var vectorScore = 0.0;
            if (!string.IsNullOrWhiteSpace(chunk.EmbeddingJson) && queryVector.Length > 0)
            {
                var docVector = JsonSerializer.Deserialize<float[]>(chunk.EmbeddingJson);
                if (docVector is not null && docVector.Length == queryVector.Length)
                {
                    vectorScore = Math.Max(0.0, CosineSimilarity(queryVector, docVector));
                }
            }

            // Require at least one lexical match or strong semantic overlap
            var combined = overlapCount == 0
                ? vectorScore * 0.25
                : (0.65 * lexicalScore) + (0.35 * vectorScore);

            if (combined >= MinRelevanceScore && overlapCount > 0)
            {
                scored.Add(new RetrievedChunk(
                    chunk.ArticleId,
                    chunk.ArticleTitle,
                    chunk.ArticleCategory,
                    chunk.ChunkIndex,
                    chunk.Content,
                    Math.Round(combined, 4)));
            }
        }

        return scored
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.ChunkIndex)
            .Take(topK)
            .ToList();
    }

    private static HashSet<string> Tokenize(string text)
    {
        return TokenRegex()
            .Matches(text.ToLowerInvariant())
            .Select(m => m.Value)
            .Where(t => !StopWords.Contains(t))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static double CosineSimilarity(float[] a, float[] b)
    {
        double dot = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
        }
        return dot;
    }

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "the", "and", "for", "with", "that", "this", "from", "are", "was", "have",
        "has", "but", "not", "you", "your", "our", "can", "into", "when", "what"
    };

    [GeneratedRegex(@"[a-z0-9]{2,}")]
    private static partial Regex TokenRegex();
}
