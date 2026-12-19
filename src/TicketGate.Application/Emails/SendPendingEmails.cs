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

    /// <summary>
    /// How long one delivery may take before it counts as failed: well inside <see cref="Lease"/>, so no other sender
    /// claims a message while it is still being sent.
    /// </summary>
    public static readonly TimeSpan SendTimeout = TimeSpan.FromMinutes(1);

    public async Task<EmailDeliveryResult> HandleAsync(SendPendingEmailsCommand command, CancellationToken cancellationToken)
    {
        var (sent, failed) = (0, 0);
        var settings = options.Value;

        foreach (var email in await outbox.ListDueAsync(clock.GetUtcNow(), BatchSize, cancellationToken))
        {
            var now = clock.GetUtcNow();
            var leaseUntil = WholeMicroseconds(now + Lease);
            if (await outbox.ClaimAsync(email.Id, now, leaseUntil, cancellationToken) is not { } failedBefore)
            {
                continue;
            }

            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(SendTimeout);
                await sender.SendAsync(email, timeout.Token);
            }
            // Anything but the API shutting down is a failed attempt, a send that timed out included.
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                failed++;
                var attempts = failedBefore + 1;
                DateTimeOffset? next = attempts >= settings.MaxAttempts
                    ? null
                    : clock.GetUtcNow() + settings.FirstRetryDelay * Math.Pow(2, attempts - 1);
                LogFailed(logger, exception, email.Id, email.Kind, attempts, next);
                await outbox.MarkFailedAsync(email.Id, leaseUntil, exception.Message, next, CancellationToken.None);
                continue;
            }

            await outbox.MarkSentAsync(email.Id, clock.GetUtcNow(), CancellationToken.None);
            sent++;
        }

        return new EmailDeliveryResult(sent, failed);
    }

    /// <summary>PostgreSQL keeps microseconds: the lease is compared as stored, so it is cut to what is stored.</summary>
    private static DateTimeOffset WholeMicroseconds(DateTimeOffset at) =>
        new(at.Ticks - (at.Ticks % (TimeSpan.TicksPerMillisecond / 1000)), at.Offset);

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-mail {EmailId} ({Kind}) could not be sent (attempt {Attempt}); next attempt at {NextAttemptAt} (none: given up)")]
    private static partial void LogFailed(
        ILogger logger, Exception exception, Guid emailId, EmailKind kind, int attempt, DateTimeOffset? nextAttemptAt);
}
