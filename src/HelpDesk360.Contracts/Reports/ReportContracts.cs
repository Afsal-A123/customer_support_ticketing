namespace HelpDesk360.Contracts.Reports;

public sealed record ReportFilterQuery(
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    Guid? TeamId = null,
    Guid? AgentId = null,
    Guid? PriorityId = null,
    string? Status = null);

public sealed record CountByLabelDto(string Label, int Count);

public sealed record DashboardReportDto(
    int TotalTickets,
    int OpenTickets,
    int UnassignedTickets,
    int AtRiskTickets,
    int BreachedTickets,
    double FirstResponseComplianceRatePercent,
    double ResolutionComplianceRatePercent,
    double AverageFirstResponseMinutes,
    double AverageResolutionMinutes,
    IReadOnlyList<CountByLabelDto> TicketsByStatus,
    IReadOnlyList<CountByLabelDto> TicketsByPriority);

public sealed record SlaBreachItemDto(
    Guid TicketId,
    string TicketNumber,
    string Subject,
    string PriorityName,
    string Status,
    string? AssignedAgentName,
    DateTimeOffset ResponseDueAtUtc,
    DateTimeOffset ResolutionDueAtUtc,
    bool IsResponseBreached,
    bool IsResolutionBreached,
    DateTimeOffset CreatedAtUtc);

public sealed record AtRiskTicketDto(
    Guid TicketId,
    string TicketNumber,
    string Subject,
    string PriorityName,
    string Status,
    string? AssignedAgentName,
    string RiskType,
    DateTimeOffset DeadlineUtc,
    int MinutesRemaining);

public sealed record AgentPerformanceDto(
    Guid AgentId,
    string AgentName,
    string TeamName,
    bool IsAvailable,
    int TotalAssigned,
    int ActiveTickets,
    int ResolvedTickets,
    int BreachedTickets,
    double AverageFirstResponseMinutes,
    double AverageResolutionMinutes);
