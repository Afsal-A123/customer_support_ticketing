using FluentValidation;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.Chat;
using HelpDesk360.Contracts.Tickets;

namespace HelpDesk360.Application.Features.Chat;

public interface IChatService
{
    Task<ChatSessionDto> StartSessionAsync(Guid actorUserId, StartChatSessionRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<ChatSessionDto>> GetSessionsAsync(Guid actorUserId, IReadOnlyList<string> roles, CancellationToken cancellationToken);
    Task<ChatSessionDetailDto> GetSessionDetailAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid sessionId, CancellationToken cancellationToken);
    Task<ChatMessageDto> AddMessageAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid sessionId, SendChatMessageRequest request, CancellationToken cancellationToken);
    Task<TicketDetailDto> ConvertToTicketAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid sessionId, ConvertChatToTicketRequest request, CancellationToken cancellationToken);
    Task<ChatSessionDto> AssociateTicketAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid sessionId, AssociateChatTicketRequest request, CancellationToken cancellationToken);
    Task EnsureAuthorizedParticipantAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid sessionId, CancellationToken cancellationToken);
}

public sealed class ChatService : IChatService
{
    private readonly IValidator<StartChatSessionRequest> _startValidator;
    private readonly IValidator<SendChatMessageRequest> _messageValidator;
    private readonly IValidator<ConvertChatToTicketRequest> _convertValidator;
    private readonly IValidator<AssociateChatTicketRequest> _associateValidator;
    private readonly IChatWorkflowStore _store;

    public ChatService(
        IValidator<StartChatSessionRequest> startValidator,
        IValidator<SendChatMessageRequest> messageValidator,
        IValidator<ConvertChatToTicketRequest> convertValidator,
        IValidator<AssociateChatTicketRequest> associateValidator,
        IChatWorkflowStore store)
    {
        _startValidator = startValidator;
        _messageValidator = messageValidator;
        _convertValidator = convertValidator;
        _associateValidator = associateValidator;
        _store = store;
    }

    public async Task<ChatSessionDto> StartSessionAsync(
        Guid actorUserId,
        StartChatSessionRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_startValidator, request, cancellationToken);
        return await _store.StartSessionAsync(actorUserId, request, cancellationToken);
    }

    public Task<IReadOnlyList<ChatSessionDto>> GetSessionsAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken) =>
        _store.GetSessionsAsync(actorUserId, roles, cancellationToken);

    public Task<ChatSessionDetailDto> GetSessionDetailAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        CancellationToken cancellationToken) =>
        _store.GetSessionDetailAsync(actorUserId, roles, sessionId, cancellationToken);

    public async Task<ChatMessageDto> AddMessageAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        SendChatMessageRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_messageValidator, request, cancellationToken);
        return await _store.AddMessageAsync(actorUserId, roles, sessionId, request, cancellationToken);
    }

    public async Task<TicketDetailDto> ConvertToTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        ConvertChatToTicketRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_convertValidator, request, cancellationToken);
        return await _store.ConvertToTicketAsync(actorUserId, roles, sessionId, request, cancellationToken);
    }

    public async Task<ChatSessionDto> AssociateTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        AssociateChatTicketRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_associateValidator, request, cancellationToken);
        return await _store.AssociateTicketAsync(actorUserId, roles, sessionId, request, cancellationToken);
    }

    public Task EnsureAuthorizedParticipantAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        CancellationToken cancellationToken) =>
        _store.EnsureAuthorizedParticipantAsync(actorUserId, roles, sessionId, cancellationToken);
}
