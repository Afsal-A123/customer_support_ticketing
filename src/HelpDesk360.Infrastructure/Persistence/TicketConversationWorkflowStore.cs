using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using HelpDesk360.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.Infrastructure.Persistence;

public sealed class TicketConversationWorkflowStore : ITicketConversationStore
{
    private readonly AppDbContext _dbContext;
    private readonly IFileStorageService _fileStorage;
    private readonly TimeProvider _timeProvider;

    public TicketConversationWorkflowStore(
        AppDbContext dbContext,
        IFileStorageService fileStorage,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _fileStorage = fileStorage;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<TicketReplyDto>> GetRepliesAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            ticketId,
            actorUserId,
            roles,
            includeSla: false,
            cancellationToken);

        var isStaff = TicketAuthorizationRules.IsStaff(roles);

        var query = _dbContext.TicketReplies
            .AsNoTracking()
            .Where(r => r.TicketId == ticketId);

        if (!isStaff)
        {
            query = query.Where(r => r.Visibility == ReplyVisibility.Public);
        }

        var rawReplies = await query
            .OrderBy(r => r.CreatedAtUtc)
            .Select(r => new
            {
                r.Id,
                r.TicketId,
                r.SenderUserId,
                r.Message,
                r.Visibility,
                r.CreatedAtUtc,
                Attachments = r.Attachments
                    .OrderBy(a => a.CreatedAtUtc)
                    .Select(a => new TicketAttachmentDto(
                        a.Id,
                        a.TicketId,
                        a.ReplyId,
                        a.FileName,
                        a.ContentType,
                        a.SizeBytes,
                        a.CreatedAtUtc))
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        var senderIds = rawReplies.Select(r => r.SenderUserId).Distinct().ToList();
        var users = await _dbContext.Users
            .AsNoTracking()
            .Where(u => senderIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        var roleMap = await LoadPrimaryRoleMapAsync(senderIds, cancellationToken);

        return rawReplies
            .Select(r => new TicketReplyDto(
                r.Id,
                r.TicketId,
                r.SenderUserId,
                users.GetValueOrDefault(r.SenderUserId, "User"),
                roleMap.GetValueOrDefault(r.SenderUserId, RoleNames.Customer),
                r.Message,
                r.Visibility.ToString(),
                r.CreatedAtUtc,
                r.Attachments))
            .ToList();
    }

    public async Task<TicketReplyDto> AddReplyAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        AddReplyRequest request,
        bool isInternalNote,
        CancellationToken cancellationToken)
    {
        var ticket = await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            ticketId,
            actorUserId,
            roles,
            includeSla: true,
            cancellationToken);

        if (ticket.Status == TicketStatus.Closed && !isInternalNote)
        {
            throw new ConflictException("Closed tickets cannot receive public replies. Reopen the ticket first.");
        }

        var now = _timeProvider.GetUtcNow();
        var isStaff = TicketAuthorizationRules.IsStaff(roles);
        var visibility = isInternalNote ? ReplyVisibility.Internal : ReplyVisibility.Public;

        var reply = new TicketReply
        {
            Id = Guid.NewGuid(),
            TicketId = ticket.Id,
            SenderUserId = actorUserId,
            Message = request.Message.Trim(),
            Visibility = visibility,
            CreatedAtUtc = now
        };

        _dbContext.TicketReplies.Add(reply);

        if (!isInternalNote && ticket.SlaInstance is not null)
        {
            if (isStaff)
            {
                SlaLifecycleCalculator.ApplyFirstPublicAgentResponse(ticket.SlaInstance, now);
                if (ticket.Status is TicketStatus.Open or TicketStatus.Assigned)
                {
                    ticket.Status = TicketStatus.InProgress;
                }
            }
            else if (ticket.Status == TicketStatus.WaitingForCustomer)
            {
                SlaLifecycleCalculator.Resume(ticket.SlaInstance, now);
                ticket.Status = TicketStatus.InProgress;
            }
        }

        ticket.UpdatedAtUtc = now;

        var payload = JsonSerializer.Serialize(new
        {
            ticketId = ticket.Id,
            replyId = reply.Id,
            senderUserId = actorUserId,
            visibility = visibility.ToString()
        });

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = isInternalNote ? "TicketInternalNoteAdded" : "TicketReplyAdded",
            ActorUserId = actorUserId,
            PayloadJson = payload,
            CreatedAtUtc = now
        });

        if (!isInternalNote)
        {
            _dbContext.OutboxMessages.Add(new OutboxMessage
            {
                EventType = "TicketReplyAdded",
                PayloadJson = payload,
                CreatedAtUtc = now
            });
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        var senderName = await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == actorUserId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(cancellationToken) ?? "User";

        var senderRole = TicketAuthorizationRules.IsTeamLead(roles)
            ? RoleNames.TeamLead
            : TicketAuthorizationRules.IsAgent(roles)
                ? RoleNames.SupportAgent
                : RoleNames.Customer;

        return new TicketReplyDto(
            reply.Id,
            reply.TicketId,
            reply.SenderUserId,
            senderName,
            senderRole,
            reply.Message,
            reply.Visibility.ToString(),
            reply.CreatedAtUtc,
            []);
    }

    public async Task<TicketDetailDto> UpdateStatusAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        UpdateTicketStatusRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            ticketId,
            actorUserId,
            roles,
            includeSla: true,
            cancellationToken);

        var targetStatus = Enum.Parse<TicketStatus>(request.Status, ignoreCase: true);
        SlaLifecycleCalculator.ValidateStatusTransition(ticket.Status, targetStatus);

        var now = _timeProvider.GetUtcNow();
        var previousStatus = ticket.Status;

        if (ticket.SlaInstance is not null)
        {
            if (targetStatus == TicketStatus.WaitingForCustomer)
            {
                SlaLifecycleCalculator.Pause(ticket.SlaInstance, now);
            }
            else if (previousStatus == TicketStatus.WaitingForCustomer)
            {
                SlaLifecycleCalculator.Resume(ticket.SlaInstance, now);
            }
        }

        ticket.Status = targetStatus;
        ticket.UpdatedAtUtc = now;

        var payload = JsonSerializer.Serialize(new
        {
            ticketId = ticket.Id,
            previousStatus = previousStatus.ToString(),
            newStatus = targetStatus.ToString(),
            reason = request.Reason?.Trim()
        });

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = "TicketStatusChanged",
            ActorUserId = actorUserId,
            PayloadJson = payload,
            CreatedAtUtc = now
        });

        _dbContext.OutboxMessages.Add(new OutboxMessage
        {
            EventType = "TicketStatusChanged",
            PayloadJson = payload,
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return await TicketDetailQueryHelper.LoadDetailRequiredAsync(_dbContext, ticket.Id, cancellationToken);
    }

    public async Task<TicketDetailDto> ResolveTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        CancellationToken cancellationToken)
    {
        var ticket = await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            ticketId,
            actorUserId,
            roles,
            includeSla: true,
            cancellationToken);

        if (ticket.Status is TicketStatus.Resolved or TicketStatus.Closed)
        {
            throw new ConflictException($"Ticket is already '{ticket.Status}'.");
        }

        var now = _timeProvider.GetUtcNow();
        if (ticket.SlaInstance is not null)
        {
            SlaLifecycleCalculator.CompleteResolution(ticket.SlaInstance, now);
        }

        ticket.Status = TicketStatus.Resolved;
        ticket.ResolvedAtUtc = now;
        ticket.UpdatedAtUtc = now;

        var payload = JsonSerializer.Serialize(new
        {
            ticketId = ticket.Id,
            resolvedAtUtc = now,
            isResponseBreached = ticket.SlaInstance?.IsResponseBreached ?? false,
            isResolutionBreached = ticket.SlaInstance?.IsResolutionBreached ?? false
        });

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = "TicketResolved",
            ActorUserId = actorUserId,
            PayloadJson = payload,
            CreatedAtUtc = now
        });

        _dbContext.OutboxMessages.Add(new OutboxMessage
        {
            EventType = "TicketResolved",
            PayloadJson = payload,
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return await TicketDetailQueryHelper.LoadDetailRequiredAsync(_dbContext, ticket.Id, cancellationToken);
    }

    public async Task<TicketDetailDto> ReopenTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        ReopenTicketRequest request,
        CancellationToken cancellationToken)
    {
        var ticket = await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            ticketId,
            actorUserId,
            roles,
            includeSla: true,
            cancellationToken);

        if (ticket.Status is not TicketStatus.Resolved and not TicketStatus.Closed)
        {
            throw new ConflictException("Only Resolved or Closed tickets can be reopened.");
        }

        var now = _timeProvider.GetUtcNow();
        if (ticket.SlaInstance is not null)
        {
            SlaLifecycleCalculator.Reopen(ticket.SlaInstance, now);
        }

        ticket.Status = TicketStatus.Reopened;
        ticket.ResolvedAtUtc = null;
        ticket.UpdatedAtUtc = now;

        var payload = JsonSerializer.Serialize(new
        {
            ticketId = ticket.Id,
            reason = request.Reason.Trim(),
            reopenedAtUtc = now,
            workflowVersion = ticket.SlaInstance?.WorkflowVersion ?? 1
        });

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = "TicketReopened",
            ActorUserId = actorUserId,
            PayloadJson = payload,
            CreatedAtUtc = now
        });

        _dbContext.OutboxMessages.Add(new OutboxMessage
        {
            EventType = "TicketReopened",
            PayloadJson = payload,
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return await TicketDetailQueryHelper.LoadDetailRequiredAsync(_dbContext, ticket.Id, cancellationToken);
    }

    public async Task<TicketAttachmentDto> AddAttachmentAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        Guid? replyId,
        AttachmentUploadInput file,
        CancellationToken cancellationToken)
    {
        var ticket = await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            ticketId,
            actorUserId,
            roles,
            includeSla: false,
            cancellationToken);

        if (replyId.HasValue)
        {
            var replyExists = await _dbContext.TicketReplies
                .AnyAsync(r => r.Id == replyId.Value && r.TicketId == ticket.Id, cancellationToken);
            if (!replyExists)
            {
                throw new NotFoundException("Referenced ticket reply was not found.");
            }
        }

        var storageKey = await _fileStorage.SaveAsync(ticket.Id, file.FileName, file.Content, cancellationToken);
        var now = _timeProvider.GetUtcNow();

        var attachment = new TicketAttachment
        {
            Id = Guid.NewGuid(),
            TicketId = ticket.Id,
            ReplyId = replyId,
            FileName = file.FileName,
            ContentType = file.ContentType,
            SizeBytes = file.SizeBytes,
            StorageKey = storageKey,
            CreatedAtUtc = now
        };

        _dbContext.TicketAttachments.Add(attachment);
        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = ticket.Id,
            EventType = "TicketAttachmentUploaded",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                attachmentId = attachment.Id,
                fileName = attachment.FileName,
                sizeBytes = attachment.SizeBytes
            }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new TicketAttachmentDto(
            attachment.Id,
            attachment.TicketId,
            attachment.ReplyId,
            attachment.FileName,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.CreatedAtUtc);
    }

    public async Task<AttachmentDownloadResult> GetAttachmentAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid ticketId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            ticketId,
            actorUserId,
            roles,
            includeSla: false,
            cancellationToken);

        var attachment = await _dbContext.TicketAttachments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attachmentId && a.TicketId == ticketId, cancellationToken)
            ?? throw new NotFoundException("Attachment was not found.");

        if (attachment.ReplyId.HasValue && !TicketAuthorizationRules.IsStaff(roles))
        {
            var replyVisibility = await _dbContext.TicketReplies
                .AsNoTracking()
                .Where(r => r.Id == attachment.ReplyId.Value)
                .Select(r => r.Visibility)
                .FirstOrDefaultAsync(cancellationToken);

            if (replyVisibility == ReplyVisibility.Internal)
            {
                throw new ForbiddenAppException("Customers cannot access attachments on internal notes.");
            }
        }

        var stream = await _fileStorage.OpenReadAsync(attachment.StorageKey, cancellationToken);
        return new AttachmentDownloadResult(attachment.FileName, attachment.ContentType, stream);
    }

    private async Task<Dictionary<Guid, string>> LoadPrimaryRoleMapAsync(
        IReadOnlyList<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var rows = await _dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => userIds.Contains(ur.UserId))
            .Join(_dbContext.Roles.AsNoTracking(), ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, RoleName = r.Name })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.First().RoleName ?? RoleNames.Customer);
    }
}
