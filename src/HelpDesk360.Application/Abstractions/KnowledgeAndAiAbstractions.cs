using HelpDesk360.Contracts.AI;
using HelpDesk360.Contracts.Knowledge;

namespace HelpDesk360.Application.Abstractions;

public sealed record RetrievedChunk(
    Guid ArticleId,
    string ArticleTitle,
    string Category,
    int ChunkIndex,
    string Content,
    double Score);

public sealed record AiDraftGenerationRequest(
    Guid TicketId,
    string TicketNumber,
    string SanitizedSubject,
    string SanitizedDescription,
    IReadOnlyList<string> SanitizedPublicReplies,
    IReadOnlyList<RetrievedChunk> RetrievedChunks);

public sealed record AiDraftGenerationResult(
    string DraftReply,
    IReadOnlyList<Guid> CitedArticleIds,
    string ModelDeployment,
    string PromptVersion);

public interface IEmbeddingGenerator
{
    Task<float[]> GenerateEmbeddingAsync(string text, CancellationToken cancellationToken);
}

public interface IKnowledgeSearchIndex
{
    Task UpsertArticleChunksAsync(
        Guid articleId,
        string title,
        string category,
        int articleVersion,
        IReadOnlyList<(int ChunkIndex, string Content, float[] Embedding, string SearchDocumentId)> chunks,
        CancellationToken cancellationToken);

    Task RemoveArticleAsync(Guid articleId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RetrievedChunk>> SearchAsync(
        string queryText,
        float[] queryVector,
        int topK,
        CancellationToken cancellationToken);
}

public interface IAiDraftGenerator
{
    Task<AiDraftGenerationResult> GenerateDraftAsync(
        AiDraftGenerationRequest request,
        CancellationToken cancellationToken);
}

public interface IKnowledgeWorkflowStore
{
    Task<KnowledgeArticleDto> CreateArticleAsync(
        Guid actorUserId,
        CreateKnowledgeArticleRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<KnowledgeArticleDto>> GetArticlesAsync(
        bool includeNonPublished,
        string? status,
        string? category,
        string? search,
        CancellationToken cancellationToken);

    Task<KnowledgeArticleDto> GetArticleByIdAsync(
        Guid articleId,
        bool includeNonPublished,
        CancellationToken cancellationToken);

    Task<KnowledgeArticleDto> UpdateArticleAsync(
        Guid actorUserId,
        Guid articleId,
        UpdateKnowledgeArticleRequest request,
        CancellationToken cancellationToken);

    Task<KnowledgeArticleDto> PublishArticleAsync(
        Guid actorUserId,
        Guid articleId,
        CancellationToken cancellationToken);

    Task ArchiveArticleAsync(
        Guid actorUserId,
        Guid articleId,
        CancellationToken cancellationToken);
}

public interface IAiAssistanceStore
{
    Task<AiDraftResponse> GenerateDraftForTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken);

    Task<AiRiskAssessmentDto> AssessRiskForTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken);
}
