using FluentValidation;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Validators;
using HelpDesk360.Contracts.Reports;
using HelpDesk360.Contracts.Sla;
using HelpDesk360.Contracts.Tickets;

namespace HelpDesk360.Application.Features.Tickets;

public interface ITicketConversationService
{
    Task<IReadOnlyList<TicketReplyDto>> GetRepliesAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, CancellationToken cancellationToken);
    Task<TicketReplyDto> AddPublicReplyAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, AddReplyRequest request, CancellationToken cancellationToken);
    Task<TicketReplyDto> AddInternalNoteAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, AddReplyRequest request, CancellationToken cancellationToken);
    Task<TicketDetailDto> UpdateStatusAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, UpdateTicketStatusRequest request, CancellationToken cancellationToken);
    Task<TicketDetailDto> ResolveTicketAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, CancellationToken cancellationToken);
    Task<TicketDetailDto> ReopenTicketAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, ReopenTicketRequest request, CancellationToken cancellationToken);
    Task<TicketAttachmentDto> AddAttachmentAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, Guid? replyId, AttachmentUploadInput file, CancellationToken cancellationToken);
    Task<AttachmentDownloadResult> GetAttachmentAsync(Guid actorUserId, IReadOnlyList<string> roles, Guid ticketId, Guid attachmentId, CancellationToken cancellationToken);
}

public sealed class TicketConversationService : ITicketConversationService
{
    public const long MaxAttachmentBytes = 5 * 1024 * 1024;

    private static readonly Dictionary<string, string[]> AllowedExtensionsAndMimes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".txt"] = ["text/plain"],
        [".log"] = ["text/plain", "application/octet-stream"],
        [".csv"] = ["text/csv", "text/plain", "application/vnd.ms-excel"],
        [".json"] = ["application/json", "text/plain"],
        [".pdf"] = ["application/pdf"],
        [".png"] = ["image/png"],
        [".jpg"] = ["image/jpeg"],
        [".jpeg"] = ["image/jpeg"]
    };

    private readonly IValidator<AddReplyRequest> _replyValidator;
    private readonly IValidator<UpdateTicketStatusRequest> _statusValidator;
    private readonly IValidator<ReopenTicketRequest> _reopenValidator;
    private readonly ITicketConversationStore _store;

    public TicketConversationService(
        IValidator<AddReplyRequest> replyValidator,
        IValidator<UpdateTicketStatusRequest> statusValidator,
        IValidator<ReopenTicketRequest> reopenValidator,
        ITicketConversationStore store)
    {
        _replyValidator = replyValidator;
        _statusValidator = statusValidator;
        _reopenValidator = reopenValidator;
        _store = store;
    }

    public Task<IReadOnlyList<TicketReplyDto>> GetRepliesAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        return _store.GetRepliesAsync(actorUserId, roles, ticketId, cancellationToken);
    }

    public async Task<TicketReplyDto> AddPublicReplyAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        AddReplyRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_replyValidator, request, cancellationToken);
        return await _store.AddReplyAsync(actorUserId, roles, ticketId, request, isInternalNote: false, cancellationToken);
    }

    public async Task<TicketReplyDto> AddInternalNoteAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        AddReplyRequest request,
        CancellationToken cancellationToken)
    {
        if (!TicketAuthorizationRules.IsStaff(roles))
        {
            throw new ForbiddenAppException("Only support agents or team leads can add internal notes.");
        }

        await ValidatorHelper.ValidateAndThrowAsync(_replyValidator, request, cancellationToken);
        return await _store.AddReplyAsync(actorUserId, roles, ticketId, request, isInternalNote: true, cancellationToken);
    }

    public async Task<TicketDetailDto> UpdateStatusAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        UpdateTicketStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!TicketAuthorizationRules.IsStaff(roles))
        {
            throw new ForbiddenAppException("Only support agents or team leads can update ticket status.");
        }

        await ValidatorHelper.ValidateAndThrowAsync(_statusValidator, request, cancellationToken);
        return await _store.UpdateStatusAsync(actorUserId, roles, ticketId, request, cancellationToken);
    }

    public Task<TicketDetailDto> ResolveTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        if (!TicketAuthorizationRules.IsStaff(roles))
        {
            throw new ForbiddenAppException("Only support agents or team leads can resolve tickets.");
        }

        return _store.ResolveTicketAsync(actorUserId, roles, ticketId, cancellationToken);
    }

    public async Task<TicketDetailDto> ReopenTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        ReopenTicketRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_reopenValidator, request, cancellationToken);
        return await _store.ReopenTicketAsync(actorUserId, roles, ticketId, request, cancellationToken);
    }

    public Task<TicketAttachmentDto> AddAttachmentAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        Guid? replyId,
        AttachmentUploadInput file,
        CancellationToken cancellationToken)
    {
        ValidateAttachment(file);
        var sanitizedName = Path.GetFileName(file.FileName).Trim();
        var cleanInput = file with { FileName = sanitizedName };
        return _store.AddAttachmentAsync(actorUserId, roles, ticketId, replyId, cleanInput, cancellationToken);
    }

    public Task<AttachmentDownloadResult> GetAttachmentAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        return _store.GetAttachmentAsync(actorUserId, roles, ticketId, attachmentId, cancellationToken);
    }

    private static void ValidateAttachment(AttachmentUploadInput file)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(file.FileName))
        {
            errors["file"] = ["File name is required."];
        }
        else if (file.SizeBytes <= 0)
        {
            errors["file"] = ["Uploaded file cannot be empty."];
        }
        else if (file.SizeBytes > MaxAttachmentBytes)
        {
            errors["file"] = [$"File size exceeds the {MaxAttachmentBytes / (1024 * 1024)} MB limit."];
        }
        else
        {
            var ext = Path.GetExtension(file.FileName);
            if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensionsAndMimes.TryGetValue(ext, out var allowedMimes))
            {
                errors["file"] = [$"File extension '{ext}' is not permitted."];
            }
            else if (!allowedMimes.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
            {
                errors["contentType"] = [$"Content type '{file.ContentType}' is not allowed for '{ext}' files."];
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationAppException(errors);
        }
    }
}

public interface ISlaPolicyService
{
    Task<IReadOnlyList<SlaPolicyDto>> GetPoliciesAsync(CancellationToken cancellationToken);
    Task<SlaPolicyDto> CreatePolicyAsync(Guid actorUserId, CreateSlaPolicyRequest request, CancellationToken cancellationToken);
    Task<SlaPolicyDto> UpdatePolicyAsync(Guid actorUserId, Guid policyId, UpdateSlaPolicyRequest request, CancellationToken cancellationToken);
}

public sealed class SlaPolicyService : ISlaPolicyService
{
    private readonly IValidator<CreateSlaPolicyRequest> _createValidator;
    private readonly IValidator<UpdateSlaPolicyRequest> _updateValidator;
    private readonly ISlaPolicyStore _store;

    public SlaPolicyService(
        IValidator<CreateSlaPolicyRequest> createValidator,
        IValidator<UpdateSlaPolicyRequest> updateValidator,
        ISlaPolicyStore store)
    {
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _store = store;
    }

    public Task<IReadOnlyList<SlaPolicyDto>> GetPoliciesAsync(CancellationToken cancellationToken) =>
        _store.GetPoliciesAsync(cancellationToken);

    public async Task<SlaPolicyDto> CreatePolicyAsync(
        Guid actorUserId,
        CreateSlaPolicyRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_createValidator, request, cancellationToken);
        return await _store.CreatePolicyAsync(actorUserId, request, cancellationToken);
    }

    public async Task<SlaPolicyDto> UpdatePolicyAsync(
        Guid actorUserId,
        Guid policyId,
        UpdateSlaPolicyRequest request,
        CancellationToken cancellationToken)
    {
        await ValidatorHelper.ValidateAndThrowAsync(_updateValidator, request, cancellationToken);
        return await _store.UpdatePolicyAsync(actorUserId, policyId, request, cancellationToken);
    }
}

public interface IReportService
{
    Task<DashboardReportDto> GetDashboardAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken);
    Task<IReadOnlyList<SlaBreachItemDto>> GetBreachesAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken);
    Task<IReadOnlyList<AtRiskTicketDto>> GetAtRiskAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken);
    Task<IReadOnlyList<AgentPerformanceDto>> GetAgentPerformanceAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken);
}

public sealed class ReportService : IReportService
{
    private readonly IReportStore _store;

    public ReportService(IReportStore store)
    {
        _store = store;
    }

    public Task<DashboardReportDto> GetDashboardAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken) =>
        _store.GetDashboardAsync(teamLeadUserId, filter, cancellationToken);

    public Task<IReadOnlyList<SlaBreachItemDto>> GetBreachesAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken) =>
        _store.GetBreachesAsync(teamLeadUserId, filter, cancellationToken);

    public Task<IReadOnlyList<AtRiskTicketDto>> GetAtRiskAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken) =>
        _store.GetAtRiskAsync(teamLeadUserId, filter, cancellationToken);

    public Task<IReadOnlyList<AgentPerformanceDto>> GetAgentPerformanceAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken) =>
        _store.GetAgentPerformanceAsync(teamLeadUserId, filter, cancellationToken);
}
