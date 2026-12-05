namespace HelpDesk360.Contracts.Teams;

public sealed record CreateTeamRequest(string Name);

public sealed record ProvisionAgentRequest(
    string Email,
    string Password,
    string DisplayName,
    int MaxConcurrentTickets = 10);

public sealed record UpdateAgentRequest(
    bool? IsAvailable,
    int? MaxConcurrentTickets);

public sealed record TeamDto(
    Guid Id,
    string Name,
    Guid TeamLeadUserId,
    bool IsActive,
    int AgentCount,
    DateTimeOffset CreatedAtUtc);

public sealed record AgentDto(
    Guid Id,
    Guid UserId,
    Guid TeamId,
    string TeamName,
    string DisplayName,
    string Email,
    bool IsAvailable,
    int MaxConcurrentTickets,
    int ActiveTicketCount,
    DateTimeOffset CreatedAtUtc);
