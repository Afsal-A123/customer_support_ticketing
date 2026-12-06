using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Contracts.AI;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using HelpDesk360.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.Infrastructure.Persistence;

public sealed class AiAssistanceStore : IAiAssistanceStore
{
    private static readonly string[] UrgencyKeywords =
    [
        "urgent", "immediately", "asap", "outage", "down", "blocked", "critical", "charged twice", "fraud", "failed"
    ];

    private readonly AppDbContext _dbContext;
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly IKnowledgeSearchIndex _searchIndex;
    private readonly IAiDraftGenerator _draftGenerator;
    private readonly TimeProvider _timeProvider;

    public AiAssistanceStore(
        AppDbContext dbContext,
        IEmbeddingGenerator embeddingGenerator,
        IKnowledgeSearchIndex searchIndex,
        IAiDraftGenerator draftGenerator,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _embeddingGenerator = embeddingGenerator;
        _searchIndex = searchIndex;
        _draftGenerator = draftGenerator;
        _timeProvider = timeProvider;
    }

    public async Task<AiDraftResponse> GenerateDraftForTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        var ticket = await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            ticketId,
            actorUserId,
            roles,
            includeSla: false,
            cancellationToken);

        // Strictly exclude internal notes and other customers' data from retrieval & prompt context
        var publicReplies = await _dbContext.TicketReplies
            .AsNoTracking()
            .Where(r => r.TicketId == ticket.Id && r.Visibility == ReplyVisibility.Public)
            .OrderBy(r => r.CreatedAtUtc)
            .Select(r => r.Message)
            .ToListAsync(cancellationToken);

        var safeSubject = AiSafetyGuard.SanitizeUntrustedText(ticket.Subject);
        var safeDescription = AiSafetyGuard.SanitizeUntrustedText(ticket.Description);
        var safeReplies = publicReplies.Select(AiSafetyGuard.SanitizeUntrustedText).ToList();

        var retrievalQuery = $"{safeSubject} {safeDescription} {string.Join(" ", safeReplies)}";
        var queryVector = await _embeddingGenerator.GenerateEmbeddingAsync(retrievalQuery, cancellationToken);
        var retrievedChunks = await _searchIndex.SearchAsync(retrievalQuery, queryVector, topK: 3, cancellationToken);

        var generation = await _draftGenerator.GenerateDraftAsync(
            new AiDraftGenerationRequest(
                ticket.Id,
                ticket.TicketNumber,
                safeSubject,
                safeDescription,
                safeReplies,
                retrievedChunks),
            cancellationToken);

        // Grounding verification: strip any cited article ID that was not actually retrieved
        var validRetrievedByArticleId = retrievedChunks
            .GroupBy(c => c.ArticleId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Score).First());

        var verifiedCitations = generation.CitedArticleIds
            .Where(id => validRetrievedByArticleId.ContainsKey(id))
            .Distinct()
            .Select(id =>
            {
                var chunk = validRetrievedByArticleId[id];
                return new AiCitedSourceDto(chunk.ArticleId, chunk.ArticleTitle, chunk.Category, chunk.Content);
            })
            .ToList();

        var hasSufficientSources = retrievedChunks.Count > 0 && verifiedCitations.Count > 0;
        var draftText = generation.DraftReply;

        if (!hasSufficientSources && retrievedChunks.Count > 0)
        {
            draftText =
                $"Hello,\n\nThank you for contacting support regarding ticket {ticket.TicketNumber}. " +
                "The retrieved documentation could not be verified as grounded for this issue. " +
                "[Agent note: please investigate manually before replying.]";
        }

        var now = _timeProvider.GetUtcNow();
        var audit = new AiDraftAudit
        {
            Id = Guid.NewGuid(),
            TicketId = ticket.Id,
            AgentUserId = actorUserId,
            ModelDeployment = generation.ModelDeployment,
            PromptVersion = generation.PromptVersion,
            RetrievedArticleIdsJson = JsonSerializer.Serialize(verifiedCitations.Select(s => s.ArticleId)),
            DraftText = draftText,
            HasSufficientSources = hasSufficientSources,
            CreatedAtUtc = now
        };

        _dbContext.AiDraftAudits.Add(audit);
        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = "AiDraftGenerated",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                auditId = audit.Id,
                modelDeployment = audit.ModelDeployment,
                promptVersion = audit.PromptVersion,
                hasSufficientSources,
                citedArticleIds = verifiedCitations.Select(s => s.ArticleId)
            }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new AiDraftResponse(
            audit.Id,
            ticket.Id,
            draftText,
            hasSufficientSources,
            audit.ModelDeployment,
            audit.PromptVersion,
            verifiedCitations,
            now);
    }

    public async Task<AiRiskAssessmentDto> AssessRiskForTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        var ticket = await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            ticketId,
            actorUserId,
            roles,
            includeSla: true,
            cancellationToken);

        var publicReplies = await _dbContext.TicketReplies
            .AsNoTracking()
            .Where(r => r.TicketId == ticket.Id && r.Visibility == ReplyVisibility.Public)
            .OrderBy(r => r.CreatedAtUtc)
            .Select(r => new { r.SenderUserId, r.Message })
            .ToListAsync(cancellationToken);

        var customerUserId = ticket.Customer!.UserId;
        var trailingCustomerFollowUps = 0;
        for (var i = publicReplies.Count - 1; i >= 0; i--)
        {
            if (publicReplies[i].SenderUserId == customerUserId)
                trailingCustomerFollowUps++;
            else
                break;
        }

        var combinedText = $"{ticket.Subject} {ticket.Description} {string.Join(" ", publicReplies.Select(r => r.Message))}"
            .ToLowerInvariant();
        var urgencyMatches = UrgencyKeywords.Where(k => combinedText.Contains(k, StringComparison.Ordinal)).ToList();

        var now = _timeProvider.GetUtcNow();
        var nearingDeadline = ticket.SlaInstance is not null
            && ticket.Status is not TicketStatus.Resolved and not TicketStatus.Closed
            && ((ticket.SlaInstance.ResolutionDueAtUtc - now).TotalMinutes <= 30
                || (!ticket.SlaInstance.FirstRespondedAtUtc.HasValue && (ticket.SlaInstance.ResponseDueAtUtc - now).TotalMinutes <= 10));

        string riskLevel;
        string reason;
        string recommendedAction;

        if (trailingCustomerFollowUps >= 2 || (urgencyMatches.Count >= 2 && nearingDeadline))
        {
            riskLevel = "High";
            reason = trailingCustomerFollowUps >= 2
                ? $"{trailingCustomerFollowUps} consecutive customer follow-ups have not received a public response."
                : $"Multiple urgency indicators ({string.Join(", ", urgencyMatches.Take(3))}) detected with tight SLA headroom.";
            recommendedAction = "Prioritize immediate review and consider manual escalation if blocked.";
        }
        else if (trailingCustomerFollowUps == 1 || urgencyMatches.Count >= 1 || nearingDeadline)
        {
            riskLevel = "Medium";
            reason = urgencyMatches.Count >= 1
                ? $"Urgency indicator detected ({urgencyMatches[0]})."
                : "Customer waiting for response or SLA deadline approaching.";
            recommendedAction = "Review ticket queue and prepare an approved customer update.";
        }
        else
        {
            riskLevel = "Low";
            reason = "No repeated unanswered customer follow-ups or elevated urgency signals detected.";
            recommendedAction = "Continue standard SLA workflow.";
        }

        // Advisory only: never modifies TicketSlaInstance or triggers automatic escalation.
        return new AiRiskAssessmentDto(
            ticket.Id,
            riskLevel,
            reason,
            recommendedAction,
            IsAdvisoryOnly: true);
    }
}
