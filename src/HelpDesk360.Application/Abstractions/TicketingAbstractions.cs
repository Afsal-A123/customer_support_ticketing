using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Teams;
using HelpDesk360.Contracts.Tickets;

namespace HelpDesk360.Application.Abstractions;

public sealed record TicketAuthorizationContext(
    TicketDetailDto Ticket,
    Guid CustomerUserId,
    Guid? AssignedAgentUserId,
    Guid? AssignedTeamId,
    Guid? AssignedTeamLeadUserId);

public interface ITicketWorkflowStore
{
    Task<TicketDetailDto> CreateTicketAsync(
        Guid actorUserId,
        CreateTicketRequest request,
        CancellationToken cancellationToken);

    Task<PagedResult<TicketSummaryDto>> GetCustomerTicketsAsync(
        Guid actorUserId,
        TicketFilterQuery filter,
        CancellationToken cancellationToken);

    Task<PagedResult<TicketSummaryDto>> GetAgentAssignedTicketsAsync(
        Guid actorUserId,
        TicketFilterQuery filter,
        CancellationToken cancellationToken);

    Task<PagedResult<TicketSummaryDto>> GetStaffTicketsAsync(
        Guid actorUserId,
        bool isTeamLead,
        TicketFilterQuery filter,
        CancellationToken cancellationToken);

    Task<(TicketAuthorizationContext Context, Guid? ActorAgentTeamId, bool ActorLeadsAnyTeam)?> GetTicketWithAuthContextAsync(
        Guid ticketId,
        Guid actorUserId,
        CancellationToken cancellationToken);

    Task<TicketDetailDto> AssignTicketAsync(
        Guid actorUserId,
        Guid ticketId,
        AssignTicketRequest request,
        CancellationToken cancellationToken);
}

public interface ITeamAgentWorkflowStore
{
    Task<IReadOnlyList<TeamDto>> GetTeamsAsync(
        Guid actorUserId,
        bool isTeamLead,
        CancellationToken cancellationToken);

    Task<TeamDto> CreateTeamAsync(
        Guid teamLeadUserId,
        CreateTeamRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<AgentDto>> GetTeamAgentsAsync(
        Guid actorUserId,
        bool isTeamLead,
        Guid teamId,
        CancellationToken cancellationToken);

    Task<AgentDto> ProvisionAgentAsync(
        Guid teamLeadUserId,
        Guid teamId,
        ProvisionAgentRequest request,
        CancellationToken cancellationToken);

    Task<AgentDto> UpdateAgentAsync(
        Guid actorUserId,
        bool isTeamLead,
        Guid agentId,
        UpdateAgentRequest request,
        CancellationToken cancellationToken);
}
