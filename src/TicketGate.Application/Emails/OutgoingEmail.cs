namespace TicketGate.Application.Emails;

/// <summary>The business facts a Buyer hears of by e-mail; each one sends at most one message per subject.</summary>
public enum EmailKind
{
    OrderPlaced,
    OrderPaid,
    OrderExpired,
    RefundCompleted,
    CancellationDecided,
}

/// <summary>
/// A message in the transactional outbox: written, already rendered, in the transaction that records its business
/// fact, then delivered after the commit, with retries, by <see cref="SendPendingEmailsHandler"/>. A message that cannot
/// be delivered never undoes the fact. <see cref="SubjectId"/> is what the fact is about (an Order, a Refund, a
/// cancellation request): with <see cref="Kind"/>, it is unique.
/// </summary>
public sealed class OutgoingEmail
{
    private OutgoingEmail()
    {
        To = null!;
        Subject = null!;
        HtmlBody = null!;
    }

    public Guid Id { get; private set; }
    public EmailKind Kind { get; private set; }
    public Guid SubjectId { get; private set; }

    /// <summary>The Buyer it is for (whose demo inbox shows it).</summary>
    public Guid RecipientId { get; private set; }

    /// <summary>The Buyer's address when the fact happened.</summary>
    public string To { get; private set; }

    public string Subject { get; private set; }
    public string HtmlBody { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the mail server took it; null while it is still to be sent.</summary>
    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>How many deliveries failed so far.</summary>
    public int FailedAttempts { get; private set; }

    /// <summary>When it may be tried (again); null once it was sent or given up.</summary>
    public DateTimeOffset? NextAttemptAt { get; private set; }

    /// <summary>What the last failed delivery said.</summary>
    public string? LastError { get; private set; }

    public static OutgoingEmail Queue(
        EmailKind kind, Guid subjectId, Guid recipientId, string to, string subject, string htmlBody, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(to);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(htmlBody);

        return new OutgoingEmail
        {
            Id = Guid.CreateVersion7(now),
            Kind = kind,
            SubjectId = subjectId,
            RecipientId = recipientId,
            To = to,
            Subject = subject,
            HtmlBody = htmlBody,
            CreatedAt = now,
            NextAttemptAt = now,
        };
    }
}
