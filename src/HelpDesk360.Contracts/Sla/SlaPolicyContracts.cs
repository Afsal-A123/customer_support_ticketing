namespace HelpDesk360.Contracts.Sla;

public sealed record SlaPolicyDto(
    Guid Id,
    Guid PriorityId,
    string PriorityName,
    int FirstResponseMinutes,
    int ResolutionMinutes,
    int WarningThresholdMinutes,
    bool IsActive,
    DateTimeOffset CreatedAtUtc);

public sealed record CreateSlaPolicyRequest(
    Guid PriorityId,
    int FirstResponseMinutes,
    int ResolutionMinutes,
    int WarningThresholdMinutes);

public sealed record UpdateSlaPolicyRequest(
    int FirstResponseMinutes,
    int ResolutionMinutes,
    int WarningThresholdMinutes,
    bool IsActive);
