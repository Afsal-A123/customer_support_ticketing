namespace HelpDesk360.Domain.Services;

/// <summary>
/// Pure domain calculation for elapsed-time SLA deadlines and warning thresholds.
/// </summary>
public static class SlaDeadlineCalculator
{
    public static (DateTimeOffset ResponseDueAtUtc, DateTimeOffset ResolutionDueAtUtc) CalculateDeadlines(
        DateTimeOffset createdAtUtc,
        int firstResponseMinutes,
        int resolutionMinutes)
    {
        if (firstResponseMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(firstResponseMinutes), "First response minutes must be positive.");
        }

        if (resolutionMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(resolutionMinutes), "Resolution minutes must be positive.");
        }

        return (
            createdAtUtc.AddMinutes(firstResponseMinutes),
            createdAtUtc.AddMinutes(resolutionMinutes));
    }

    public static DateTimeOffset CalculateWarningAtUtc(DateTimeOffset dueAtUtc, int warningThresholdMinutes)
    {
        if (warningThresholdMinutes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(warningThresholdMinutes), "Warning threshold cannot be negative.");
        }

        return dueAtUtc.AddMinutes(-warningThresholdMinutes);
    }
}
