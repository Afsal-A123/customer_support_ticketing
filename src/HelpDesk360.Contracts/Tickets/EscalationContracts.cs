namespace HelpDesk360.Contracts.Tickets;

public sealed record TicketEscalationDto(
    Guid Id,
    Guid TicketId,
    string TicketNumber,
    string TicketSubject,
    string TicketStatus,
    Guid TeamLeadUserId,
    string EscalationType,
    string Reason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? AcknowledgedAtUtc);
