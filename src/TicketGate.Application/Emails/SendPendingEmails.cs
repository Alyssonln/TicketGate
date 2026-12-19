using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;

namespace TicketGate.Application.Emails;

public sealed record SendPendingEmailsCommand;

/// <summary>How many messages one delivery run sent, and how many failed (to be tried again, or given up).</summary>
public sealed record EmailDeliveryResult(int Sent, int Failed);

/// <summary>
/// Delivers the outbox, after the commits that wrote it: every due message is claimed (so two senders never send it
/// both), handed to the mail server, and marked sent. A failure only schedules the next attempt, doubling the wait each
/// time, up to <see cref="EmailOptions.MaxAttempts"/>; the business fact it tells of is long committed and stays.
/// </summary>
public sealed partial class SendPendingEmailsHandler(
    IEmailOutbox outbox,
    IEmailSender sender,
    IOptions<EmailOptions> options,
    TimeProvider clock,
    ILogger<SendPendingEmailsHandler> logger) : ICommandHandler<SendPendingEmailsCommand, EmailDeliveryResult>
{
    public const int BatchSize = 50;

    /// <summary>How long a claimed message is left to its sender before another may try it (a sender that died).</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    public async Task<EmailDeliveryResult> HandleAsync(SendPendingEmailsCommand command, CancellationToken cancellationToken)
    {
        var (sent, failed) = (0, 0);
        var settings = options.Value;

        foreach (var email in await outbox.ListDueAsync(clock.GetUtcNow(), BatchSize, cancellationToken))
        {
            var now = clock.GetUtcNow();
            if (!await outbox.ClaimAsync(email.Id, now, now + Lease, cancellationToken))
            {
                continue;
            }

            try
            {
                await sender.SendAsync(email, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failed++;
                var attempts = email.FailedAttempts + 1;
                DateTimeOffset? next = attempts >= settings.MaxAttempts
                    ? null
                    : clock.GetUtcNow() + settings.FirstRetryDelay * Math.Pow(2, attempts - 1);
                LogFailed(logger, exception, email.Id, email.Kind, attempts, next);
                await outbox.MarkFailedAsync(email.Id, exception.Message, next, CancellationToken.None);
                continue;
            }

            await outbox.MarkSentAsync(email.Id, clock.GetUtcNow(), CancellationToken.None);
            sent++;
        }

        return new EmailDeliveryResult(sent, failed);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-mail {EmailId} ({Kind}) could not be sent (attempt {Attempt}); next attempt at {NextAttemptAt} (none: given up)")]
    private static partial void LogFailed(
        ILogger logger, Exception exception, Guid emailId, EmailKind kind, int attempt, DateTimeOffset? nextAttemptAt);
}
