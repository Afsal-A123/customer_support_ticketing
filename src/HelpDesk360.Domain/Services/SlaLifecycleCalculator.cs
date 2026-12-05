using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using HelpDesk360.Domain.Exceptions;

namespace HelpDesk360.Domain.Services;

/// <summary>
/// Pure domain state-transition and SLA clock rules for replies, pause/resume, resolution, and reopening.
/// </summary>
public static class SlaLifecycleCalculator
{
    public const int ReopenMinimumGraceMinutes = 60;

    public static void ApplyFirstPublicAgentResponse(TicketSlaInstance sla, DateTimeOffset respondedAtUtc)
    {
        if (sla.FirstRespondedAtUtc.HasValue)
        {
            return;
        }

        sla.FirstRespondedAtUtc = respondedAtUtc;
        sla.IsResponseBreached = respondedAtUtc > sla.ResponseDueAtUtc;
    }

    public static void Pause(TicketSlaInstance sla, DateTimeOffset pausedAtUtc)
    {
        if (sla.PausedAtUtc.HasValue)
        {
            return;
        }

        sla.PausedAtUtc = pausedAtUtc;
    }

    public static void Resume(TicketSlaInstance sla, DateTimeOffset resumedAtUtc)
    {
        if (!sla.PausedAtUtc.HasValue)
        {
            return;
        }

        var pausedSeconds = Math.Max(0, (int)(resumedAtUtc - sla.PausedAtUtc.Value).TotalSeconds);
        sla.TotalPausedSeconds += pausedSeconds;

        if (!sla.FirstRespondedAtUtc.HasValue)
        {
            sla.ResponseDueAtUtc = sla.ResponseDueAtUtc.AddSeconds(pausedSeconds);
        }

        sla.ResolutionDueAtUtc = sla.ResolutionDueAtUtc.AddSeconds(pausedSeconds);
        sla.PausedAtUtc = null;
    }

    public static void CompleteResolution(TicketSlaInstance sla, DateTimeOffset resolvedAtUtc)
    {
        Resume(sla, resolvedAtUtc);

        sla.ResolvedAtUtc = resolvedAtUtc;
        sla.IsResolutionBreached = resolvedAtUtc > sla.ResolutionDueAtUtc;

        if (!sla.FirstRespondedAtUtc.HasValue && resolvedAtUtc > sla.ResponseDueAtUtc)
        {
            sla.IsResponseBreached = true;
        }
    }

    public static void Reopen(TicketSlaInstance sla, DateTimeOffset reopenedAtUtc)
    {
        sla.ResolvedAtUtc = null;
        sla.PausedAtUtc = null;
        sla.WorkflowVersion += 1;

        var minimumDue = reopenedAtUtc.AddMinutes(ReopenMinimumGraceMinutes);
        if (sla.ResolutionDueAtUtc < minimumDue)
        {
            sla.ResolutionDueAtUtc = minimumDue;
        }
    }

    public static void ValidateStatusTransition(TicketStatus current, TicketStatus target)
    {
        if (current == target)
        {
            throw new DomainException($"Ticket is already in '{current}' status.");
        }

        var allowed = current switch
        {
            TicketStatus.Open => target is TicketStatus.Assigned or TicketStatus.InProgress or TicketStatus.WaitingForCustomer,
            TicketStatus.Assigned => target is TicketStatus.InProgress or TicketStatus.WaitingForCustomer,
            TicketStatus.InProgress => target is TicketStatus.WaitingForCustomer,
            TicketStatus.WaitingForCustomer => target is TicketStatus.InProgress,
            TicketStatus.Resolved => target is TicketStatus.Closed,
            TicketStatus.Reopened => target is TicketStatus.InProgress or TicketStatus.WaitingForCustomer,
            _ => false
        };

        if (!allowed)
        {
            throw new DomainException($"Transition from '{current}' to '{target}' is not permitted.");
        }
    }
}
