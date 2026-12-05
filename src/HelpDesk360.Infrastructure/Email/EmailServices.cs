using System.Net;
using System.Net.Mail;
using HelpDesk360.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HelpDesk360.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string Provider { get; set; } = "Logging";
    public string FromAddress { get; set; } = "noreply@helpdesk360.local";
    public string SmtpHost { get; set; } = string.Empty;
    public int SmtpPort { get; set; } = 587;
    public string SmtpUsername { get; set; } = string.Empty;
    public string SmtpPassword { get; set; } = string.Empty;
    public bool UseSsl { get; set; } = true;
}

public sealed class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _logger;

    public LoggingEmailSender(ILogger<LoggingEmailSender> logger)
    {
        _logger = logger;
    }

    public Task SendAsync(EmailNotificationMessage message, CancellationToken cancellationToken)
    {
        // Log only delivery metadata — never log credentials or sensitive message bodies.
        _logger.LogInformation(
            "Email notification dispatched (local adapter): To={Recipient} Subject={Subject} TicketId={TicketId} CorrelationId={CorrelationId}",
            message.ToEmail,
            message.Subject,
            message.TicketId,
            message.CorrelationId);

        return Task.CompletedTask;
    }
}

public sealed class SmtpEmailSender : IEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(EmailNotificationMessage message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.SmtpHost) || string.IsNullOrWhiteSpace(_options.FromAddress))
        {
            throw new InvalidOperationException(
                "Email:SmtpHost and Email:FromAddress must be configured (via Key Vault or environment) when Email:Provider is Smtp.");
        }

        using var mail = new MailMessage(_options.FromAddress, message.ToEmail, message.Subject, message.PlainTextBody);
        using var client = new SmtpClient(_options.SmtpHost, _options.SmtpPort)
        {
            EnableSsl = _options.UseSsl
        };

        if (!string.IsNullOrWhiteSpace(_options.SmtpUsername))
        {
            client.Credentials = new NetworkCredential(_options.SmtpUsername, _options.SmtpPassword);
        }

        await client.SendMailAsync(mail, cancellationToken);

        _logger.LogInformation(
            "Email notification sent via SMTP: To={Recipient} Subject={Subject} TicketId={TicketId} CorrelationId={CorrelationId}",
            message.ToEmail,
            message.Subject,
            message.TicketId,
            message.CorrelationId);
    }
}
