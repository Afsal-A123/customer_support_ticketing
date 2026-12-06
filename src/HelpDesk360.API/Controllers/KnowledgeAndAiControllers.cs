using HelpDesk360.API.Authorization;
using HelpDesk360.Application.Features.Knowledge;
using HelpDesk360.Contracts.AI;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Knowledge;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HelpDesk360.API.Controllers;

[ApiController]
[Route("api/v1/knowledge/articles")]
[Authorize]
public sealed class KnowledgeController : ControllerBase
{
    private readonly IKnowledgeService _knowledgeService;

    public KnowledgeController(IKnowledgeService knowledgeService)
    {
        _knowledgeService = knowledgeService;
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.TeamLead)]
    [ProducesResponseType<KnowledgeArticleDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<KnowledgeArticleDto>> CreateArticle(
        [FromBody] CreateKnowledgeArticleRequest request,
        CancellationToken cancellationToken)
    {
        var created = await _knowledgeService.CreateArticleAsync(User.GetUserId(), request, cancellationToken);
        return CreatedAtAction(nameof(GetArticleById), new { id = created.Id }, created);
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<KnowledgeArticleDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<KnowledgeArticleDto>>> GetArticles(
        [FromQuery] string? status,
        [FromQuery] string? category,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var articles = await _knowledgeService.GetArticlesAsync(
            User.GetRoles(),
            status,
            category,
            search,
            cancellationToken);
        return Ok(articles);
    }

    [HttpGet("search")]
    [ProducesResponseType<IReadOnlyList<KnowledgeSearchHitDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<KnowledgeSearchHitDto>>> SearchPublished(
        [FromQuery] string q,
        [FromQuery] int topK = 5,
        CancellationToken cancellationToken = default)
    {
        var hits = await _knowledgeService.SearchPublishedAsync(q, topK, cancellationToken);
        return Ok(hits);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<KnowledgeArticleDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<KnowledgeArticleDto>> GetArticleById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var article = await _knowledgeService.GetArticleByIdAsync(User.GetRoles(), id, cancellationToken);
        return Ok(article);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = RoleNames.TeamLead)]
    [ProducesResponseType<KnowledgeArticleDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<KnowledgeArticleDto>> UpdateArticle(
        Guid id,
        [FromBody] UpdateKnowledgeArticleRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _knowledgeService.UpdateArticleAsync(User.GetUserId(), id, request, cancellationToken);
        return Ok(updated);
    }

    [HttpPost("{id:guid}/publish")]
    [Authorize(Roles = RoleNames.TeamLead)]
    [ProducesResponseType<KnowledgeArticleDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<KnowledgeArticleDto>> PublishArticle(
        Guid id,
        CancellationToken cancellationToken)
    {
        var published = await _knowledgeService.PublishArticleAsync(User.GetUserId(), id, cancellationToken);
        return Ok(published);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = RoleNames.TeamLead)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ArchiveArticle(
        Guid id,
        CancellationToken cancellationToken)
    {
        await _knowledgeService.ArchiveArticleAsync(User.GetUserId(), id, cancellationToken);
        return NoContent();
    }
}

[ApiController]
[Route("api/v1/tickets/{id:guid}")]
[Authorize(Roles = $"{RoleNames.SupportAgent},{RoleNames.TeamLead}")]
[EnableRateLimiting("ai")]
public sealed class AiAssistanceController : ControllerBase
{
    private readonly IAiAssistanceService _aiService;

    public AiAssistanceController(IAiAssistanceService aiService)
    {
        _aiService = aiService;
    }

    [HttpPost("ai-drafts")]
    [ProducesResponseType<AiDraftResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AiDraftResponse>> GenerateDraft(
        Guid id,
        CancellationToken cancellationToken)
    {
        var draft = await _aiService.GenerateDraftAsync(User.GetUserId(), User.GetRoles(), id, cancellationToken);
        return Ok(draft);
    }

    [HttpGet("ai-risk")]
    [ProducesResponseType<AiRiskAssessmentDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AiRiskAssessmentDto>> AssessRisk(
        Guid id,
        CancellationToken cancellationToken)
    {
        var risk = await _aiService.AssessRiskAsync(User.GetUserId(), User.GetRoles(), id, cancellationToken);
        return Ok(risk);
    }
}
