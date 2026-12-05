using System.Text;
using System.Text.Json;
using HelpDesk360.Application.Abstractions;
using HelpDesk360.Application.Exceptions;
using HelpDesk360.Application.Features.Tickets;
using HelpDesk360.Contracts.Chat;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Contracts.Tickets;
using HelpDesk360.Domain.Entities;
using HelpDesk360.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HelpDesk360.Infrastructure.Persistence;

public sealed class ChatWorkflowStore : IChatWorkflowStore
{
    private readonly AppDbContext _dbContext;
    private readonly ITicketWorkflowStore _ticketStore;
    private readonly TimeProvider _timeProvider;

    public ChatWorkflowStore(
        AppDbContext dbContext,
        ITicketWorkflowStore ticketStore,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _ticketStore = ticketStore;
        _timeProvider = timeProvider;
    }

    public async Task<ChatSessionDto> StartSessionAsync(
        Guid actorUserId,
        StartChatSessionRequest request,
        CancellationToken cancellationToken)
    {
        var customer = await _dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.UserId == actorUserId, cancellationToken)
            ?? throw new ForbiddenAppException("Only registered customers can initiate a support chat session.");

        Guid? assignedAgentId = null;
        if (request.TicketId.HasValue)
        {
            var ticket = await _dbContext.Tickets
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == request.TicketId.Value, cancellationToken)
                ?? throw new NotFoundException("Referenced ticket was not found.");

            if (ticket.CustomerId != customer.Id)
            {
                throw new ForbiddenAppException("You can only link chat sessions to your own tickets.");
            }

            assignedAgentId = ticket.AssignedAgentId;
        }

        var now = _timeProvider.GetUtcNow();
        var session = new ChatSession
        {
            Id = Guid.NewGuid(),
            CustomerId = customer.Id,
            AssignedAgentId = assignedAgentId,
            TicketId = request.TicketId,
            Subject = request.Subject.Trim(),
            Status = ChatSessionStatus.Active,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _dbContext.ChatSessions.Add(session);
        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = session.Id,
            EventType = "ChatSessionStarted",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                chatSessionId = session.Id,
                ticketId = session.TicketId
            }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return await LoadSessionDtoAsync(session.Id, cancellationToken);
    }

    public async Task<IReadOnlyList<ChatSessionDto>> GetSessionsAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        CancellationToken cancellationToken)
    {
        var query = _dbContext.ChatSessions.AsNoTracking();

        if (TicketAuthorizationRules.IsTeamLead(roles))
        {
            var leadTeamIds = await _dbContext.Teams
                .AsNoTracking()
                .Where(t => t.TeamLeadUserId == actorUserId && t.IsActive)
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);

            query = query.Where(s =>
                s.AssignedAgentId == null ||
                (s.AssignedAgent != null && leadTeamIds.Contains(s.AssignedAgent.TeamId)));
        }
        else if (TicketAuthorizationRules.IsAgent(roles))
        {
            var agent = await _dbContext.Agents
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.UserId == actorUserId, cancellationToken)
                ?? throw new ForbiddenAppException("Agent profile was not found.");

            query = query.Where(s =>
                s.AssignedAgentId == null ||
                s.AssignedAgentId == agent.Id ||
                (s.AssignedAgent != null && s.AssignedAgent.TeamId == agent.TeamId));
        }
        else
        {
            var customerId = await _dbContext.Customers
                .AsNoTracking()
                .Where(c => c.UserId == actorUserId)
                .Select(c => (Guid?)c.Id)
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new ForbiddenAppException("Customer profile was not found.");

            query = query.Where(s => s.CustomerId == customerId);
        }

        var raw = await query
            .OrderByDescending(s => s.UpdatedAtUtc)
            .Select(s => new
            {
                s.Id,
                s.CustomerId,
                CustomerUserId = s.Customer!.UserId,
                s.AssignedAgentId,
                AssignedAgentUserId = s.AssignedAgent != null ? (Guid?)s.AssignedAgent.UserId : null,
                s.TicketId,
                TicketNumber = s.Ticket != null ? s.Ticket.TicketNumber : null,
                s.Subject,
                s.Status,
                s.CreatedAtUtc,
                s.UpdatedAtUtc
            })
            .ToListAsync(cancellationToken);

        var userIds = raw
            .SelectMany(x => x.AssignedAgentUserId.HasValue
                ? new[] { x.CustomerUserId, x.AssignedAgentUserId.Value }
                : [x.CustomerUserId])
            .Distinct()
            .ToList();

        var names = await _dbContext.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        return raw.Select(x => new ChatSessionDto(
            x.Id,
            x.CustomerId,
            names.GetValueOrDefault(x.CustomerUserId, "Customer"),
            x.AssignedAgentId,
            x.AssignedAgentUserId.HasValue ? names.GetValueOrDefault(x.AssignedAgentUserId.Value, "Agent") : null,
            x.TicketId,
            x.TicketNumber,
            x.Subject,
            x.Status.ToString(),
            x.CreatedAtUtc,
            x.UpdatedAtUtc)).ToList();
    }

    public async Task<ChatSessionDetailDto> GetSessionDetailAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        await LoadAuthorizedSessionAsync(actorUserId, roles, sessionId, cancellationToken);
        var sessionDto = await LoadSessionDtoAsync(sessionId, cancellationToken);

        var rawMessages = await _dbContext.ChatMessages
            .AsNoTracking()
            .Where(m => m.ChatSessionId == sessionId)
            .OrderBy(m => m.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var senderIds = rawMessages.Select(m => m.SenderUserId).Distinct().ToList();
        var names = senderIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _dbContext.Users
                .AsNoTracking()
                .Where(u => senderIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        var roleMap = await LoadPrimaryRoleMapAsync(senderIds, cancellationToken);

        var messages = rawMessages
            .Select(m => new ChatMessageDto(
                m.Id,
                m.ChatSessionId,
                m.SenderUserId,
                names.GetValueOrDefault(m.SenderUserId, "User"),
                roleMap.GetValueOrDefault(m.SenderUserId, RoleNames.Customer),
                m.Message,
                m.CreatedAtUtc))
            .ToList();

        return new ChatSessionDetailDto(sessionDto, messages);
    }

    public async Task<ChatMessageDto> AddMessageAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        SendChatMessageRequest request,
        CancellationToken cancellationToken)
    {
        var session = await LoadAuthorizedSessionAsync(actorUserId, roles, sessionId, cancellationToken);
        if (session.Status == ChatSessionStatus.Closed)
        {
            throw new ConflictException("Cannot send messages to a closed chat session.");
        }

        var now = _timeProvider.GetUtcNow();

        // If an unassigned session receives a reply from an agent, claim it for that agent
        if (session.AssignedAgentId is null && TicketAuthorizationRules.IsAgent(roles))
        {
            var agentId = await _dbContext.Agents
                .AsNoTracking()
                .Where(a => a.UserId == actorUserId)
                .Select(a => (Guid?)a.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (agentId.HasValue)
            {
                session.AssignedAgentId = agentId.Value;
            }
        }

        var message = new ChatMessage
        {
            Id = Guid.NewGuid(),
            ChatSessionId = session.Id,
            SenderUserId = actorUserId,
            Message = request.Message.Trim(),
            CreatedAtUtc = now
        };

        session.UpdatedAtUtc = now;
        _dbContext.ChatMessages.Add(message);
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

        return new ChatMessageDto(
            message.Id,
            message.ChatSessionId,
            message.SenderUserId,
            senderName,
            senderRole,
            message.Message,
            message.CreatedAtUtc);
    }

    public async Task<TicketDetailDto> ConvertToTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        ConvertChatToTicketRequest request,
        CancellationToken cancellationToken)
    {
        var session = await LoadAuthorizedSessionAsync(actorUserId, roles, sessionId, cancellationToken);
        if (session.TicketId.HasValue)
        {
            throw new ConflictException("This chat session is already associated with a ticket.");
        }

        var messages = await _dbContext.ChatMessages
            .AsNoTracking()
            .Where(m => m.ChatSessionId == session.Id)
            .OrderBy(m => m.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var transcriptBuilder = new StringBuilder();
        transcriptBuilder.AppendLine($"Converted from live chat session ({session.Subject}).");
        if (messages.Count > 0)
        {
            transcriptBuilder.AppendLine();
            transcriptBuilder.AppendLine("Chat transcript:");
            var userIds = messages.Select(m => m.SenderUserId).Distinct().ToList();
            var names = await _dbContext.Users
                .AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

            foreach (var msg in messages)
            {
                var who = names.GetValueOrDefault(msg.SenderUserId, "User");
                transcriptBuilder.AppendLine($"[{msg.CreatedAtUtc:u}] {who}: {msg.Message}");
            }
        }
        else
        {
            transcriptBuilder.AppendLine("Initiated via live chat support widget.");
        }

        var subject = string.IsNullOrWhiteSpace(request.Subject)
            ? session.Subject
            : request.Subject.Trim();

        var createdTicket = await _ticketStore.CreateTicketAsync(
            session.Customer!.UserId,
            new CreateTicketRequest(
                subject,
                transcriptBuilder.ToString(),
                request.Category.Trim(),
                request.PriorityId,
                "Chat"),
            cancellationToken);

        session.TicketId = createdTicket.Id;
        session.Status = ChatSessionStatus.ConvertedToTicket;
        session.UpdatedAtUtc = _timeProvider.GetUtcNow();
        if (session.AssignedAgentId is null && createdTicket.AssignedAgentId.HasValue)
        {
            session.AssignedAgentId = createdTicket.AssignedAgentId;
        }

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = session.Id,
            EventType = "ChatConvertedToTicket",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                chatSessionId = session.Id,
                ticketId = createdTicket.Id,
                ticketNumber = createdTicket.TicketNumber
            }),
            CreatedAtUtc = session.UpdatedAtUtc
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return createdTicket;
    }

    public async Task<ChatSessionDto> AssociateTicketAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        AssociateChatTicketRequest request,
        CancellationToken cancellationToken)
    {
        var session = await LoadAuthorizedSessionAsync(actorUserId, roles, sessionId, cancellationToken);
        var ticket = await TicketDetailQueryHelper.LoadAuthorizedTicketAsync(
            _dbContext,
            request.TicketId,
            actorUserId,
            roles,
            includeSla: false,
            cancellationToken);

        if (ticket.CustomerId != session.CustomerId)
        {
            throw new ForbiddenAppException("Cannot associate a chat session with another customer's ticket.");
        }

        var now = _timeProvider.GetUtcNow();
        session.TicketId = ticket.Id;
        session.UpdatedAtUtc = now;

        _dbContext.AuditLogs.Add(new AuditLog
        {
            AggregateId = session.Id,
            EventType = "ChatAssociatedWithTicket",
            ActorUserId = actorUserId,
            PayloadJson = JsonSerializer.Serialize(new
            {
                chatSessionId = session.Id,
                ticketId = ticket.Id
            }),
            CreatedAtUtc = now
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
        return await LoadSessionDtoAsync(session.Id, cancellationToken);
    }

    public async Task EnsureAuthorizedParticipantAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        await LoadAuthorizedSessionAsync(actorUserId, roles, sessionId, cancellationToken);
    }

    private async Task<ChatSession> LoadAuthorizedSessionAsync(
        Guid actorUserId,
        IReadOnlyList<string> roles,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await _dbContext.ChatSessions
            .Include(s => s.Customer)
            .Include(s => s.AssignedAgent)
            .ThenInclude(a => a!.Team)
            .FirstOrDefaultAsync(s => s.Id == sessionId, cancellationToken)
            ?? throw new NotFoundException("Chat session was not found.");

        if (TicketAuthorizationRules.IsTeamLead(roles))
        {
            var actorLeadsAnyTeam = await _dbContext.Teams
                .AsNoTracking()
                .AnyAsync(t => t.TeamLeadUserId == actorUserId && t.IsActive, cancellationToken);

            var allowed = session.AssignedAgent?.Team?.TeamLeadUserId == actorUserId
                || (session.AssignedAgentId is null && actorLeadsAnyTeam);

            if (!allowed)
            {
                throw new ForbiddenAppException("You do not have access to this chat session.");
            }

            return session;
        }

        if (TicketAuthorizationRules.IsAgent(roles))
        {
            var agentTeamId = await _dbContext.Agents
                .AsNoTracking()
                .Where(a => a.UserId == actorUserId)
                .Select(a => (Guid?)a.TeamId)
                .FirstOrDefaultAsync(cancellationToken);

            var allowed = session.AssignedAgentId is null
                || session.AssignedAgent?.UserId == actorUserId
                || (agentTeamId.HasValue && session.AssignedAgent?.TeamId == agentTeamId);

            if (!allowed)
            {
                throw new ForbiddenAppException("You do not have access to this chat session.");
            }

            return session;
        }

        if (session.Customer?.UserId != actorUserId)
        {
            throw new ForbiddenAppException("Customers can only access their own chat sessions.");
        }

        return session;
    }

    private async Task<ChatSessionDto> LoadSessionDtoAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var raw = await _dbContext.ChatSessions
            .AsNoTracking()
            .Where(s => s.Id == sessionId)
            .Select(s => new
            {
                s.Id,
                s.CustomerId,
                CustomerUserId = s.Customer!.UserId,
                s.AssignedAgentId,
                AssignedAgentUserId = s.AssignedAgent != null ? (Guid?)s.AssignedAgent.UserId : null,
                s.TicketId,
                TicketNumber = s.Ticket != null ? s.Ticket.TicketNumber : null,
                s.Subject,
                s.Status,
                s.CreatedAtUtc,
                s.UpdatedAtUtc
            })
            .FirstAsync(cancellationToken);

        var userIds = raw.AssignedAgentUserId.HasValue
            ? new[] { raw.CustomerUserId, raw.AssignedAgentUserId.Value }
            : [raw.CustomerUserId];

        var names = await _dbContext.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        return new ChatSessionDto(
            raw.Id,
            raw.CustomerId,
            names.GetValueOrDefault(raw.CustomerUserId, "Customer"),
            raw.AssignedAgentId,
            raw.AssignedAgentUserId.HasValue ? names.GetValueOrDefault(raw.AssignedAgentUserId.Value, "Agent") : null,
            raw.TicketId,
            raw.TicketNumber,
            raw.Subject,
            raw.Status.ToString(),
            raw.CreatedAtUtc,
            raw.UpdatedAtUtc);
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
