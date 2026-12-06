using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Contracts.Knowledge;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using HelpDesk360.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.Infrastructure.Persistence;

public sealed class KnowledgeWorkflowStore : IKnowledgeWorkflowStore
{
    private readonly AppDbContext _dbContext;
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly IKnowledgeSearchIndex _searchIndex;
    private readonly TimeProvider _timeProvider;

    public KnowledgeWorkflowStore(
        AppDbContext dbContext,
        IEmbeddingGenerator embeddingGenerator,
        IKnowledgeSearchIndex searchIndex,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _embeddingGenerator = embeddingGenerator;
        _searchIndex = searchIndex;
        _timeProvider = timeProvider;
    }

    public async Task<KnowledgeArticleDto> CreateArticleAsync(
        Guid actorUserId,
        CreateKnowledgeArticleRequest request,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var article = new KnowledgeArticle
        {
            Id = Guid.NewGuid(),
            Title = request.Title.Trim(),
            Content = request.Content.Trim(),
            Category = request.Category.Trim(),
            Status = request.PublishImmediately ? KnowledgeArticleStatus.Published : KnowledgeArticleStatus.Draft,
            Version = 1,
            CreatedByUserId = actorUserId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            PublishedAtUtc = request.PublishImmediately ? now : null
        };

        _dbContext.KnowledgeArticles.Add(article);
        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = article.Id,
            EventType = "KnowledgeArticleCreated",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new { articleId = article.Id, status = article.Status.ToString() }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (article.Status == KnowledgeArticleStatus.Published)
        {
            await IndexArticleAsync(article, cancellationToken);
        }

        return await LoadArticleDtoRequiredAsync(article.Id, cancellationToken);
    }

    public async Task<IReadOnlyList<KnowledgeArticleDto>> GetArticlesAsync(
        bool includeNonPublished,
        string? status,
        string? category,
        string? search,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.KnowledgeArticles.AsNoTracking();

        if (!includeNonPublished)
        {
            query = query.Where(a => a.Status == KnowledgeArticleStatus.Published);
        }
        else if (!string.IsNullOrWhiteSpace(status)
            && Enum.TryParse<KnowledgeArticleStatus>(status, ignoreCase: true, out var statusFilter))
        {
            query = query.Where(a => a.Status == statusFilter);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim().ToLowerInvariant();
            query = query.Where(a => a.Category.ToLower() == cat);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(a =>
                a.Title.ToLower().Contains(term) ||
                a.Content.ToLower().Contains(term) ||
                a.Category.ToLower().Contains(term));
        }

        return await query
            .OrderByDescending(a => a.UpdatedAtUtc)
            .Select(a => new KnowledgeArticleDto(
                a.Id,
                a.Title,
                a.Content,
                a.Category,
                a.Status.ToString(),
                a.Version,
                a.Chunks.Count,
                a.CreatedByUserId,
                a.CreatedAtUtc,
                a.UpdatedAtUtc,
                a.PublishedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<KnowledgeArticleDto> GetArticleByIdAsync(
        Guid articleId,
        bool includeNonPublished,
        CancellationToken cancellationToken)
    {
        var article = await _dbContext.KnowledgeArticles
            .AsNoTracking()
            .Where(a => a.Id == articleId)
            .Select(a => new KnowledgeArticleDto(
                a.Id,
                a.Title,
                a.Content,
                a.Category,
                a.Status.ToString(),
                a.Version,
                a.Chunks.Count,
                a.CreatedByUserId,
                a.CreatedAtUtc,
                a.UpdatedAtUtc,
                a.PublishedAtUtc))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Knowledge article was not found.");

        if (!includeNonPublished && article.Status != nameof(KnowledgeArticleStatus.Published))
        {
            throw new ForbiddenAppException("Only published knowledge articles are accessible to customers.");
        }

        return article;
    }

    public async Task<KnowledgeArticleDto> UpdateArticleAsync(
        Guid actorUserId,
        Guid articleId,
        UpdateKnowledgeArticleRequest request,
        CancellationToken cancellationToken)
    {
        var article = await _dbContext.KnowledgeArticles
            .FirstOrDefaultAsync(a => a.Id == articleId, cancellationToken)
            ?? throw new NotFoundException("Knowledge article was not found.");

        if (article.Status == KnowledgeArticleStatus.Archived)
        {
            throw new ConflictException("Archived knowledge articles cannot be edited.");
        }

        var now = _timeProvider.GetUtcNow();
        article.Title = request.Title.Trim();
        article.Content = request.Content.Trim();
        article.Category = request.Category.Trim();
        article.Version += 1;
        article.UpdatedAtUtc = now;

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = article.Id,
            EventType = "KnowledgeArticleUpdated",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new { articleId = article.Id, version = article.Version }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (article.Status == KnowledgeArticleStatus.Published)
        {
            await IndexArticleAsync(article, cancellationToken);
        }

        return await LoadArticleDtoRequiredAsync(article.Id, cancellationToken);
    }

    public async Task<KnowledgeArticleDto> PublishArticleAsync(
        Guid actorUserId,
        Guid articleId,
        CancellationToken cancellationToken)
    {
        var article = await _dbContext.KnowledgeArticles
            .FirstOrDefaultAsync(a => a.Id == articleId, cancellationToken)
            ?? throw new NotFoundException("Knowledge article was not found.");

        var now = _timeProvider.GetUtcNow();
        article.Status = KnowledgeArticleStatus.Published;
        article.PublishedAtUtc ??= now;
        article.UpdatedAtUtc = now;

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = article.Id,
            EventType = "KnowledgeArticlePublished",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new { articleId = article.Id, version = article.Version }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        await IndexArticleAsync(article, cancellationToken);

        return await LoadArticleDtoRequiredAsync(article.Id, cancellationToken);
    }

    public async Task ArchiveArticleAsync(
        Guid actorUserId,
        Guid articleId,
        CancellationToken cancellationToken)
    {
        var article = await _dbContext.KnowledgeArticles
            .FirstOrDefaultAsync(a => a.Id == articleId, cancellationToken)
            ?? throw new NotFoundException("Knowledge article was not found.");

        var now = _timeProvider.GetUtcNow();
        article.Status = KnowledgeArticleStatus.Archived;
        article.UpdatedAtUtc = now;

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = article.Id,
            EventType = "KnowledgeArticleArchived",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new { articleId = article.Id }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        await _searchIndex.RemoveArticleAsync(article.Id, cancellationToken);
    }

    private async Task IndexArticleAsync(KnowledgeArticle article, CancellationToken cancellationToken)
    {
        var rawChunks = KnowledgeTextChunker.ChunkText($"{article.Title}\n\n{article.Content}");
        var indexedChunks = new List<(int ChunkIndex, string Content, float[] Embedding, string SearchDocumentId)>();

        for (var i = 0; i < rawChunks.Count; i++)
        {
            var chunkText = rawChunks[i];
            var embedding = await _embeddingGenerator.GenerateEmbeddingAsync(chunkText, cancellationToken);
            var docId = $"{article.Id:N}-{i}";
            indexedChunks.Add((i, chunkText, embedding, docId));
        }

        await _searchIndex.UpsertArticleChunksAsync(
            article.Id,
            article.Title,
            article.Category,
            article.Version,
            indexedChunks,
            cancellationToken);
    }

    private Task<KnowledgeArticleDto> LoadArticleDtoRequiredAsync(Guid articleId, CancellationToken cancellationToken)
    {
        return _dbContext.KnowledgeArticles
            .AsNoTracking()
            .Where(a => a.Id == articleId)
            .Select(a => new KnowledgeArticleDto(
                a.Id,
                a.Title,
                a.Content,
                a.Category,
                a.Status.ToString(),
                a.Version,
                a.Chunks.Count,
                a.CreatedByUserId,
                a.CreatedAtUtc,
                a.UpdatedAtUtc,
                a.PublishedAtUtc))
            .FirstAsync(cancellationToken);
    }
}
