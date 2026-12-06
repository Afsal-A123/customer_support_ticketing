namespace HelpDesk360.Contracts.AI;

public sealed record AiCitedSourceDto(
    Guid ArticleId,
    string Title,
    string Category,
    string Excerpt);

public sealed record AiDraftResponse(
    Guid AuditId,
    Guid TicketId,
    string DraftReply,
    bool HasSufficientSources,
    string ModelDeployment,
    string PromptVersion,
    IReadOnlyList<AiCitedSourceDto> Sources,
    DateTimeOffset GeneratedAtUtc);

public sealed record AiRiskAssessmentDto(
    Guid TicketId,
    string RiskLevel,
    string Reason,
    string RecommendedAction,
    bool IsAdvisoryOnly);
