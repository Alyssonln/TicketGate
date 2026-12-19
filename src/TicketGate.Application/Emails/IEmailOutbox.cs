namespace TicketGate.Application.Emails;

/// <summary>
/// Port: the transactional outbox. <see cref="Enqueue"/> tracks a message for the unit of work, so it is saved in the
/// transaction of the fact it tells of; delivery changes are conditional UPDATEs, so two senders never both send one.
/// </summary>
public interface IEmailOutbox
{
    void Enqueue(OutgoingEmail email);

    /// <summary>Everything ever queued for this Buyer, oldest first (the demo inbox reads it).</summary>
    Task<IReadOnlyList<OutgoingEmail>> ListForRecipientAsync(Guid recipientId, CancellationToken cancellationToken);

    /// <summary>Messages not yet sent whose next attempt is due by <paramref name="now"/>, oldest first.</summary>
    Task<IReadOnlyList<OutgoingEmail>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Claims a due message for one delivery attempt, pushing its next attempt to <paramref name="leaseUntil"/>, so
    /// another sender leaves it alone meanwhile. Returns how many attempts had failed before this one, as the claim
    /// found it; null if someone else claimed or sent it first.
    /// </summary>
    Task<int?> ClaimAsync(Guid emailId, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken);

    /// <summary>It was handed to the mail server: sent, whoever holds it now (sending it again would only repeat it).</summary>
    Task MarkSentAsync(Guid emailId, DateTimeOffset sentAt, CancellationToken cancellationToken);

    /// <summary>
    /// Records a failed attempt, if the claim that ends at <paramref name="claimedUntil"/> still holds it (a sender
    /// whose lease ran out leaves the message to whoever claimed it next). <paramref name="nextAttemptAt"/> null gives
    /// it up: it stays unsent in the outbox.
    /// </summary>
    Task MarkFailedAsync(
        Guid emailId,
        DateTimeOffset claimedUntil,
        string failure,
        DateTimeOffset? nextAttemptAt,
        CancellationToken cancellationToken);
}

/// <summary>Port: hands a message to the mail server (SMTP). Throws when it could not.</summary>
public interface IEmailSender
{
    Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken);
}

/// <summary>Port: turns a message's content into the HTML body e-mail clients show (server-rendered templates).</summary>
public interface IEmailRenderer
{
    Task<string> RenderHtmlAsync(EmailContent content, CancellationToken cancellationToken);
}
