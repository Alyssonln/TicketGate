using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using TicketGate.Application.Emails;

namespace TicketGate.Infrastructure.Emails;

/// <summary>Settings under <c>Emails:Smtp</c>: the mail server (Mailpit in development).</summary>
public sealed class SmtpOptions
{
    public const string Section = "Emails:Smtp";

    public string Host { get; set; } = "localhost";

    public int Port { get; set; } = 1025;

    /// <summary>Whether to require TLS (STARTTLS); Mailpit in development has none.</summary>
    public bool UseTls { get; set; }

    public string? UserName { get; set; }

    public string? Password { get; set; }
}

/// <summary>Delivers over SMTP with MailKit, one connection per message (few messages, and a server that may restart).</summary>
internal sealed class MailKitEmailSender(IOptions<SmtpOptions> smtp, IOptions<EmailOptions> emails) : IEmailSender
{
    public async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);

        using var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(emails.Value.From));
        message.To.Add(MailboxAddress.Parse(email.To));
        message.Subject = email.Subject;
        // A stable id: a retry after a send whose answer was lost is recognisably the same message.
        message.MessageId = $"{email.Id:N}@ticketgate";
        message.Body = new BodyBuilder { HtmlBody = email.HtmlBody }.ToMessageBody();

        var settings = smtp.Value;
        using var client = new SmtpClient();
        await client.ConnectAsync(
            settings.Host,
            settings.Port,
            settings.UseTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None,
            cancellationToken);
        if (settings.UserName is not null)
        {
            await client.AuthenticateAsync(settings.UserName, settings.Password ?? "", cancellationToken);
        }

        await client.SendAsync(new SendRequest(message), cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
    }
}
