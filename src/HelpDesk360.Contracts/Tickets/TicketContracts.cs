namespace HelpDesk360.Contracts.Tickets;

public sealed record CreateTicketRequest(
    string Subject,
    string Description,
    string Category,
    Guid PriorityId,
    string Channel = "Web");

public sealed record AssignTicketRequest(
    Guid AgentId,
    string Reason);

public sealed record TicketSlaDto(
    DateTimeOffset ResponseDueAtUtc,
    DateTimeOffset ResolutionDueAtUtc,
    DateTimeOffset? FirstRespondedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    bool IsResponseBreached,
    bool IsResolutionBreached,
    int WarningThresholdMinutes);

public sealed record TicketSummaryDto(
    Guid Id,
    string TicketNumber,
    string Subject,
    string Category,
    string Status,
    string Channel,
    Guid PriorityId,
    string PriorityName,
    Guid CustomerId,
    string CustomerName,
    Guid? AssignedAgentId,
    string? AssignedAgentName,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? ResponseDueAtUtc,
    DateTimeOffset? ResolutionDueAtUtc,
    bool IsResponseBreached,
    bool IsResolutionBreached);

public sealed record TicketAssignmentHistoryDto(
    Guid Id,
    Guid AgentId,
    string AgentName,
    Guid? AssignedByUserId,
    string Reason,
    DateTimeOffset AssignedAtUtc,
    DateTimeOffset? UnassignedAtUtc);

public sealed record TicketDetailDto(
    Guid Id,
    string TicketNumber,
    string Subject,
    string Description,
    string Category,
    string Status,
    string Channel,
    Guid PriorityId,
    string PriorityName,
    Guid CustomerId,
    string CustomerName,
    Guid? AssignedAgentId,
    string? AssignedAgentName,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    TicketSlaDto? Sla,
    IReadOnlyList<TicketAssignmentHistoryDto> AssignmentHistory,
    IReadOnlyList<TicketAttachmentDto> Attachments);

public sealed record TicketFilterQuery(
    string? Status = null,
    Guid? PriorityId = null,
    Guid? AssignedAgentId = null,
    bool UnassignedOnly = false,
    string? Search = null,
    int Page = 1,
    int PageSize = 20);
