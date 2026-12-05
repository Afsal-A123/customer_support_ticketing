using FluentValidation;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;

namespace HelpDesk360.Application.Features.Tickets;

public interface ITicketService
{
    Task<TicketDetailDto> CreateTicketAsync(Guid actorUserId, CreateTicketRequest request, CancellationToken cancellationToken);
    Task<PagedResult<TicketSummaryDto>> GetMyTicketsAsync(Guid actorUserId, TicketFilterQuery filter, CancellationToken cancellationToken);
    Task<PagedResult<TicketSummaryDto>> GetAgentTicketsAsync(Guid actorUserId, TicketFilterQuery filter, CancellationToken cancellationToken);
    Task<PagedResult<TicketSummaryDto>> GetStaffTicketsAsync(Guid actorUserId, IReadOnlyList<string> roles, TicketFilterQuery filter, CancellationToken cancellationToken);
    Task<TicketDetailDto> GetTicketByIdAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, CancellationToken cancellationToken);
    Task<TicketDetailDto> AssignTicketAsync(Guid actorUserId, Guid ticketId, AssignTicketRequest request, CancellationToken cancellationToken);
}

public sealed class TicketService : ITicketService
{
    private readonly IValidator<CreateTicketRequest> _createValidator;
    private readonly IValidator<AssignTicketRequest> _assignValidator;
    private readonly ITicketWorkflowStore _store;

    public TicketService(
        IValidator<CreateTicketRequest> createValidator,
        IValidator<AssignTicketRequest> assignValidator,
        ITicketWorkflowStore store)
    {
        _createValidator = createValidator;
        _assignValidator = assignValidator;
        _store = store;
    }

    public async Task<TicketDetailDto> CreateTicketAsync(
        Guid actorUserId,
        CreateTicketRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_createValidator, request, cancellationToken);
        return await _store.CreateTicketAsync(actorUserId, request, cancellationToken);
    }

    public Task<PagedResult<TicketSummaryDto>> GetMyTicketsAsync(
        Guid actorUserId,
        TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        return _store.GetCustomerTicketsAsync(actorUserId, NormalizeFilter(filter), cancellationToken);
    }

    public Task<PagedResult<TicketSummaryDto>> GetAgentTicketsAsync(
        Guid actorUserId,
        TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        return _store.GetAgentAssignedTicketsAsync(actorUserId, NormalizeFilter(filter), cancellationToken);
    }

    public Task<PagedResult<TicketSummaryDto>> GetStaffTicketsAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        TicketFilterQuery filter,
        CancellationToken cancellationToken)
    {
        var isTeamLead = roles.Contains(RoleNames.TeamLead, StringComparer.OrdinalIgnoreCase);
        var isAgent = roles.Contains(RoleNames.SupportAgent, StringComparer.OrdinalIgnoreCase);

        if (!isTeamLead && !isAgent)
        {
            throw new ForbiddenAppException("Only support agents or team leads can query staff ticket queues.");
        }

        return _store.GetStaffTicketsAsync(actorUserId, isTeamLead, NormalizeFilter(filter), cancellationToken);
    }

    public async Task<TicketDetailDto> GetTicketByIdAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        var result = await _store.GetTicketWithAuthContextAsync(ticketId, actorUserId, cancellationToken);
        if (result is null)
        {
            throw new NotFoundException("Ticket was not found.");
        }

        var (context, actorAgentTeamId, actorLeadsAnyTeam) = result.Value;

        var isTeamLead = roles.Contains(RoleNames.TeamLead, StringComparer.OrdinalIgnoreCase);
        if (isTeamLead)
        {
            var canLeadView = context.AssignedTeamLeadUserId == actorUserId
                || (context.Ticket.AssignedAgentId is null && actorLeadsAnyTeam);

            if (!canLeadView)
            {
                throw new ForbiddenAppException("You do not have access to tickets outside your team scope.");
            }

            return context.Ticket;
        }

        var isAgent = roles.Contains(RoleNames.SupportAgent, StringComparer.OrdinalIgnoreCase);
        if (isAgent)
        {
            var canAgentView = context.AssignedAgentUserId == actorUserId
                || (context.AssignedTeamId is not null && context.AssignedTeamId == actorAgentTeamId);

            if (!canAgentView)
            {
                throw new ForbiddenAppException("You can only access tickets assigned to you or your team.");
            }

            return context.Ticket;
        }

        if (context.CustomerUserId == actorUserId)
        {
            return context.Ticket;
        }

        throw new ForbiddenAppException("Customers can only view their own tickets.");
    }

    public async Task<TicketDetailDto> AssignTicketAsync(
        Guid actorUserId,
        Guid ticketId,
        AssignTicketRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_assignValidator, request, cancellationToken);
        return await _store.AssignTicketAsync(actorUserId, ticketId, request, cancellationToken);
    }

    private static TicketFilterQuery NormalizeFilter(TicketFilterQuery filter)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        return filter with { Page = page, PageSize = pageSize };
    }
}
