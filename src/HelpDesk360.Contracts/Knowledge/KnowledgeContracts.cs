namespace HelpDesk360.Contracts.Knowledge;

public sealed record CreateKnowledgeArticleRequest(
    string Title,
    string Content,
    string Category,
    bool PublishImmediately = false);

public sealed record UpdateKnowledgeArticleRequest(
    string Title,
    string Content,
    string Category);

public sealed record KnowledgeArticleDto(
    Guid Id,
    string Title,
    string Content,
    string Category,
    string Status,
    int Version,
    int ChunkCount,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? PublishedAtUtc);

public sealed record KnowledgeSearchHitDto(
    Guid ArticleId,
    string ArticleTitle,
    string Category,
    int ChunkIndex,
    string Excerpt,
    double Score);
