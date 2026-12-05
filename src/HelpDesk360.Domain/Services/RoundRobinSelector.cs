namespace HelpDesk360.Domain.Services;

/// <summary>
/// Deterministic round-robin candidate selector over ordered eligible agents.
/// </summary>
public static class RoundRobinSelector
{
    public sealed record Candidate(Guid AgentId, int ActiveTicketCount, int MaxConcurrentTickets);

    public static Guid? SelectNextAgent(
        IReadOnlyList<Candidate> orderedCandidates,
        Guid? lastAssignedAgentId)
    {
        var eligible = orderedCandidates
            .Where(c => c.ActiveTicketCount < c.MaxConcurrentTickets)
            .ToList();

        if (eligible.Count == 0)
        {
            return null;
        }

        if (lastAssignedAgentId is null)
        {
            return eligible[0].AgentId;
        }

        // Find the last assigned agent in the full ordered candidate list so that
        // if that agent became unavailable or hit capacity, we still advance cleanly.
        var lastFullIndex = -1;
        for (var i = 0; i < orderedCandidates.Count; i++)
        {
            if (orderedCandidates[i].AgentId == lastAssignedAgentId.Value)
            {
                lastFullIndex = i;
                break;
            }
        }

        if (lastFullIndex < 0)
        {
            return eligible[0].AgentId;
        }

        for (var offset = 1; offset <= orderedCandidates.Count; offset++)
        {
            var idx = (lastFullIndex + offset) % orderedCandidates.Count;
            var candidate = orderedCandidates[idx];
            if (candidate.ActiveTicketCount < candidate.MaxConcurrentTickets)
            {
                return candidate.AgentId;
            }
        }

        return null;
    }
}
