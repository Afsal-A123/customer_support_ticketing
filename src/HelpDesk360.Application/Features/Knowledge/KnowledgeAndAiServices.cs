using FluentValidation;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.AI;
using HelpDesk360.Contracts.Knowledge;

namespace HelpDesk360.Application.Features.Knowledge;

public interface IKnowledgeService
{
    Task<KnowledgeArticleDto> CreateArticleAsync(Guid actorUserId, CreateKnowledgeArticleRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<KnowledgeArticleDto>> GetArticlesAsync(IReadOnlyList<string> roles, string? status, string? category, string? search, CancellationToken cancellationToken);
    Task<KnowledgeArticleDto> GetArticleByIdAsync(IReadOnlyList<string> roles, Guid articleId, CancellationToken cancellationToken);
    Task<KnowledgeArticleDto> UpdateArticleAsync(Guid actorUserId, Guid articleId, UpdateKnowledgeArticleRequest request, CancellationToken cancellationToken);
    Task<KnowledgeArticleDto> PublishArticleAsync(Guid actorUserId, Guid articleId, CancellationToken cancellationToken);
    Task ArchiveArticleAsync(Guid actorUserId, Guid articleId, CancellationToken cancellationToken);
    Task<IReadOnlyList<KnowledgeSearchHitDto>> SearchPublishedAsync(string query, int topK, CancellationToken cancellationToken);
}

public sealed class KnowledgeService : IKnowledgeService
{
    private readonly IValidator<CreateKnowledgeArticleRequest> _createValidator;
    private readonly IValidator<UpdateKnowledgeArticleRequest> _updateValidator;
    private readonly IKnowledgeWorkflowStore _store;
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly IKnowledgeSearchIndex _searchIndex;

    public KnowledgeService(
        IValidator<CreateKnowledgeArticleRequest> createValidator,
        IValidator<UpdateKnowledgeArticleRequest> updateValidator,
        IKnowledgeWorkflowStore store,
        IEmbeddingGenerator embeddingGenerator,
        IKnowledgeSearchIndex searchIndex)
    {
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _store = store;
        _embeddingGenerator = embeddingGenerator;
        _searchIndex = searchIndex;
    }

    public async Task<KnowledgeArticleDto> CreateArticleAsync(
        Guid actorUserId,
        CreateKnowledgeArticleRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_createValidator, request, cancellationToken);
        return await _store.CreateArticleAsync(actorUserId, request, cancellationToken);
    }

    public Task<IReadOnlyList<KnowledgeArticleDto>> GetArticlesAsync(
        IReadOnlyList<string> roles,
        string? status,
        string? category,
        string? search,
        CancellationToken cancellationToken)
    {
        var includeNonPublished = TicketAuthorizationRules.IsStaff(roles);
        return _store.GetArticlesAsync(includeNonPublished, status, category, search, cancellationToken);
    }

    public Task<KnowledgeArticleDto> GetArticleByIdAsync(
        IReadOnlyList<string> roles,
        Guid articleId,
        CancellationToken cancellationToken)
    {
        var includeNonPublished = TicketAuthorizationRules.IsStaff(roles);
        return _store.GetArticleByIdAsync(articleId, includeNonPublished, cancellationToken);
    }

    public async Task<KnowledgeArticleDto> UpdateArticleAsync(
        Guid actorUserId,
        Guid articleId,
        UpdateKnowledgeArticleRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_updateValidator, request, cancellationToken);
        return await _store.UpdateArticleAsync(actorUserId, articleId, request, cancellationToken);
    }

    public Task<KnowledgeArticleDto> PublishArticleAsync(
        Guid actorUserId,
        Guid articleId,
        CancellationToken cancellationToken) =>
        _store.PublishArticleAsync(actorUserId, articleId, cancellationToken);

    public Task ArchiveArticleAsync(
        Guid actorUserId,
        Guid articleId,
        CancellationToken cancellationToken) =>
        _store.ArchiveArticleAsync(actorUserId, articleId, cancellationToken);

    public async Task<IReadOnlyList<KnowledgeSearchHitDto>> SearchPublishedAsync(
        string query,
        int topK,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var clampedTopK = Math.Clamp(topK, 1, 20);
        var vector = await _embeddingGenerator.GenerateEmbeddingAsync(query, cancellationToken);
        var chunks = await _searchIndex.SearchAsync(query, vector, clampedTopK, cancellationToken);

        return chunks
            .Select(c => new KnowledgeSearchHitDto(
                c.ArticleId,
                c.ArticleTitle,
                c.Category,
                c.ChunkIndex,
                c.Content,
                c.Score))
            .ToList();
    }
}

public interface IAiAssistanceService
{
    Task<AiDraftResponse> GenerateDraftAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, CancellationToken cancellationToken);
    Task<AiRiskAssessmentDto> AssessRiskAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, CancellationToken cancellationToken);
}

public sealed class AiAssistanceService : IAiAssistanceService
{
    private readonly IAiAssistanceStore _store;

    public AiAssistanceService(IAiAssistanceStore store)
    {
        _store = store;
    }

    public Task<AiDraftResponse> GenerateDraftAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        if (!TicketAuthorizationRules.IsStaff(roles))
        {
            throw new ForbiddenAppException("Only support agents or team leads can generate AI reply drafts.");
        }

        return _store.GenerateDraftForTicketAsync(actorUserId, roles, ticketId, cancellationToken);
    }

    public Task<AiRiskAssessmentDto> AssessRiskAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        if (!TicketAuthorizationRules.IsStaff(roles))
        {
            throw new ForbiddenAppException("Only support agents or team leads can request AI risk assessments.");
        }

        return _store.AssessRiskForTicketAsync(actorUserId, roles, ticketId, cancellationToken);
    }
}
