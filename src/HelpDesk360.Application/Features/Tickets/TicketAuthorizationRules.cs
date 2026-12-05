using HelpDesk360.Application.Exceptions;
using HelpDesk360.Contracts.Common;

namespace HelpDesk360.Application.Features.Tickets;

public static class TicketAuthorizationRules
{
    public static bool IsTeamLead(IReadOnlyList<string> roles) =>
        roles.Contains(RoleNames.TeamLead, StringComparer.OrdinalIgnoreCase);

    public static bool IsAgent(IReadOnlyList<string> roles) =>
        roles.Contains(RoleNames.SupportAgent, StringComparer.OrdinalIgnoreCase);

    public static bool IsStaff(IReadOnlyList<string> roles) =>
        IsTeamLead(roles) || IsAgent(roles);

    public static void EnsureCanView(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid customerUserId,
        Guid? assignedAgentId,
        Guid? assignedAgentUserId,
        Guid? assignedTeamId,
        Guid? assignedTeamLeadUserId,
        Guid? actorAgentTeamId,
        bool actorLeadsAnyTeam)
    {
        if (IsTeamLead(roles))
        {
            var canLeadView = assignedTeamLeadUserId == actorUserId
                || (assignedAgentId is null && actorLeadsAnyTeam);
            if (!canLeadView)
            {
                throw new ForbiddenAppException("You do not have access to tickets outside your team scope.");
            }
            return;
        }

        if (IsAgent(roles))
        {
            var canAgentView = assignedAgentUserId == actorUserId
                || (assignedTeamId is not null && assignedTeamId == actorAgentTeamId);
            if (!canAgentView)
            {
                throw new ForbiddenAppException("You can only access tickets assigned to you or your team.");
            }
            return;
        }

        if (customerUserId != actorUserId)
        {
            throw new ForbiddenAppException("Customers can only access their own tickets.");
        }
    }
}
