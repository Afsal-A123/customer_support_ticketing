using HelpDesk360.Domain.Enums;

namespace HelpDesk360.Domain.Entities;

public sealed class KnowledgeArticle : BaseEntity
{
    public required string Title { get; set; }
    public required string Content { get; set; }
    public required string Category { get; set; }
    public KnowledgeArticleStatus Status { get; set; } = KnowledgeArticleStatus.Draft;
    public int Version { get; set; } = 1;
    public Guid CreatedByUserId { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAtUtc { get; set; }

    public ICollection<KnowledgeArticleChunk> Chunks { get; init; } = [];
}

public sealed class KnowledgeArticleChunk : BaseEntity
{
    public Guid ArticleId { get; init; }
    public KnowledgeArticle? Article { get; set; }
    public int ChunkIndex { get; init; }
    public required string Content { get; init; }
    public required string SearchDocumentId { get; init; }
    public string? EmbeddingJson { get; init; }
    public int ArticleVersion { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class AiDraftAudit : BaseEntity
{
    public Guid TicketId { get; init; }
    public Guid AgentUserId { get; init; }
    public required string ModelDeployment { get; init; }
    public required string PromptVersion { get; init; }
    public required string RetrievedArticleIdsJson { get; init; }
    public required string DraftText { get; init; }
    public bool HasSufficientSources { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}
