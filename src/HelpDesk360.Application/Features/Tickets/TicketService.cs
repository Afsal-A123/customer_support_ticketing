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

        TicketAuthorizationRules.EnsureCanView(
            actorUserId,
            roles,
            context.CustomerUserId,
            context.Ticket.AssignedAgentId,
            context.AssignedAgentUserId,
            context.AssignedTeamId,
            context.AssignedTeamLeadUserId,
            actorAgentTeamId,
            actorLeadsAnyTeam);

        return context.Ticket;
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
