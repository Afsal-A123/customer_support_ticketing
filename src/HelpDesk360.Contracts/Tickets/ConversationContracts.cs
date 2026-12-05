namespace HelpDesk360.Contracts.Tickets;

public sealed record AddReplyRequest(string Message);

public sealed record UpdateTicketStatusRequest(string Status, string? Reason = null);

public sealed record ReopenTicketRequest(string Reason);

public sealed record TicketAttachmentDto(
    Guid Id,
    Guid TicketId,
    Guid? ReplyId,
    string FileName,
    string ContentType,
    long SizeBytes,
    DateTimeOffset CreatedAtUtc);

public sealed record TicketReplyDto(
    Guid Id,
    Guid TicketId,
    Guid SenderUserId,
    string SenderDisplayName,
    string SenderRole,
    string Message,
    string Visibility,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<TicketAttachmentDto> Attachments);
