using FluentValidation;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Teams;

namespace HelpDesk360.Application.Features.Teams;

public interface ITeamAgentService
{
    Task<IReadOnlyList<TeamDto>> GetTeamsAsync(Guid actorUserId, IReadOnlyList<string> roles, CancellationToken cancellationToken);
    Task<TeamDto> CreateTeamAsync(Guid teamLeadUserId, CreateTeamRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<AgentDto>> GetTeamAgentsAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid teamId, CancellationToken cancellationToken);
    Task<AgentDto> ProvisionAgentAsync(Guid teamLeadUserId, Guid teamId, ProvisionAgentRequest request, CancellationToken cancellationToken);
    Task<AgentDto> UpdateAgentAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid agentId, UpdateAgentRequest request, CancellationToken cancellationToken);
}

public sealed class TeamAgentService : ITeamAgentService
{
    private readonly IValidator<CreateTeamRequest> _createTeamValidator;
    private readonly IValidator<ProvisionAgentRequest> _provisionAgentValidator;
    private readonly IValidator<UpdateAgentRequest> _updateAgentValidator;
    private readonly ITeamAgentWorkflowStore _store;

    public TeamAgentService(
        IValidator<CreateTeamRequest> createTeamValidator,
        IValidator<ProvisionAgentRequest> provisionAgentValidator,
        IValidator<UpdateAgentRequest> updateAgentValidator,
        ITeamAgentWorkflowStore store)
    {
        _createTeamValidator = createTeamValidator;
        _provisionAgentValidator = provisionAgentValidator;
        _updateAgentValidator = updateAgentValidator;
        _store = store;
    }

    public Task<IReadOnlyList<TeamDto>> GetTeamsAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken)
    {
        var isTeamLead = EnsureStaffRole(roles);
        return _store.GetTeamsAsync(actorUserId, isTeamLead, cancellationToken);
    }

    public async Task<TeamDto> CreateTeamAsync(
        Guid teamLeadUserId,
        CreateTeamRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_createTeamValidator, request, cancellationToken);
        return await _store.CreateTeamAsync(teamLeadUserId, request, cancellationToken);
    }

    public Task<IReadOnlyList<AgentDto>> GetTeamAgentsAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid teamId,
        CancellationToken cancellationToken)
    {
        var isTeamLead = EnsureStaffRole(roles);
        return _store.GetTeamAgentsAsync(actorUserId, isTeamLead, teamId, cancellationToken);
    }

    public async Task<AgentDto> ProvisionAgentAsync(
        Guid teamLeadUserId,
        Guid teamId,
        ProvisionAgentRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_provisionAgentValidator, request, cancellationToken);
        return await _store.ProvisionAgentAsync(teamLeadUserId, teamId, request, cancellationToken);
    }

    public async Task<AgentDto> UpdateAgentAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid agentId,
        UpdateAgentRequest request,
        CancellationToken cancellationToken)
    {
        var isTeamLead = EnsureStaffRole(roles);
        await ValidatorHelper.ValidateAndThrowAsync(_updateAgentValidator, request, cancellationToken);
        return await _store.UpdateAgentAsync(actorUserId, isTeamLead, agentId, request, cancellationToken);
    }

    private static bool EnsureStaffRole(IReadOnlyList<string> roles)
    {
        var isTeamLead = roles.Contains(RoleNames.TeamLead, StringComparer.OrdinalIgnoreCase);
        var isAgent = roles.Contains(RoleNames.SupportAgent, StringComparer.OrdinalIgnoreCase);
        if (!isTeamLead && !isAgent)
        {
            throw new ForbiddenAppException("Only support agents or team leads can access team resources.");
        }

        return isTeamLead;
    }
}
