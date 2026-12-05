using HelpDesk360.Contracts.Reports;
using HelpDesk360.Contracts.Sla;
using HelpDesk360.Contracts.Tickets;

namespace HelpDesk360.Application.Abstractions;

public sealed record AttachmentUploadInput(
    string FileName,
    string ContentType,
    long SizeBytes,
    Stream Content);

public sealed record AttachmentDownloadResult(
    string FileName,
    string ContentType,
    Stream Content);

public interface IFileStorageService
{
    Task<string> SaveAsync(Guid ticketId, string safeFileName, Stream content, CancellationToken cancellationToken);
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken);
}

public interface ITicketConversationStore
{
    Task<IReadOnlyList<TicketReplyDto>> GetRepliesAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken);

    Task<TicketReplyDto> AddReplyAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        AddReplyRequest request,
        bool isInternalNote,
        CancellationToken cancellationToken);

    Task<TicketDetailDto> UpdateStatusAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        UpdateTicketStatusRequest request,
        CancellationToken cancellationToken);

    Task<TicketDetailDto> ResolveTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken);

    Task<TicketDetailDto> ReopenTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        ReopenTicketRequest request,
        CancellationToken cancellationToken);

    Task<TicketAttachmentDto> AddAttachmentAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        Guid? replyId,
        AttachmentUploadInput file,
        CancellationToken cancellationToken);

    Task<AttachmentDownloadResult> GetAttachmentAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        Guid attachmentId,
        CancellationToken cancellationToken);
}

public interface ISlaPolicyStore
{
    Task<IReadOnlyList<SlaPolicyDto>> GetPoliciesAsync(CancellationToken cancellationToken);
    Task<SlaPolicyDto> CreatePolicyAsync(Guid actorUserId, CreateSlaPolicyRequest request, CancellationToken cancellationToken);
    Task<SlaPolicyDto> UpdatePolicyAsync(Guid actorUserId, Guid policyId, UpdateSlaPolicyRequest request, CancellationToken cancellationToken);
}

public interface IReportStore
{
    Task<DashboardReportDto> GetDashboardAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken);
    Task<IReadOnlyList<SlaBreachItemDto>> GetBreachesAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken);
    Task<IReadOnlyList<AtRiskTicketDto>> GetAtRiskAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken);
    Task<IReadOnlyList<AgentPerformanceDto>> GetAgentPerformanceAsync(Guid teamLeadUserId, ReportFilterQuery filter, CancellationToken cancellationToken);
}
