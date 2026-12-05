namespace HelpDesk360.Application.Abstractions;

public sealed record EmailNotificationMessage(
    string ToEmail,
    string Subject,
    string PlainTextBody,
    Guid? TicketId,
    Guid CorrelationId);

/// <summary>
/// Email delivery adapter; backed by local logger in development and SMTP/provider + Key Vault in Azure.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailNotificationMessage message, CancellationToken cancellationToken);
}
