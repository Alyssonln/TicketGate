namespace TicketGate.Application.Payments;

/// <summary>A Pix received by the provider for one of the platform's Charges.</summary>
/// <param name="EndToEndId">The Pix's id in the instant payment system: unique, what tells a repeat apart.</param>
/// <param name="Txid">The Charge it paid (the Order's id in hex).</param>
/// <param name="Amount">In reais.</param>
/// <param name="PaidAt">When it was paid, by the provider's clock (UTC).</param>
public sealed record PixPayment(string EndToEndId, string Txid, decimal Amount, DateTimeOffset PaidAt);

/// <summary>
/// How the platform heard of a Pix: the provider's webhook, or asking for a Charge whose webhook was lost
/// (reconciliation, before its Order expires).
/// </summary>
public enum PixSource
{
    Webhook,
    Reconciliation,
}

/// <summary>The provider gave back (DEVOLVIDO) the Devolução <see cref="RefundId"/> of the Pix <see cref="EndToEndId"/>.</summary>
public sealed record PixRefundNotice(string EndToEndId, string RefundId, DateTimeOffset CompletedAt);

/// <summary>What a webhook from the provider turned out to be.</summary>
public abstract record PixWebhookReading
{
    private PixWebhookReading()
    {
    }

    /// <summary>Not signed by the provider, or signed too long ago (a replay): nothing in it can be trusted.</summary>
    public sealed record Rejected : PixWebhookReading;

    /// <summary>Signed, but not a body the platform understands.</summary>
    public sealed record Malformed : PixWebhookReading;

    /// <summary>
    /// What it reports: Pix received, and Devoluções concluded (BACEN lists those inside the Pix they give back; such
    /// a Pix is not reported as received again).
    /// </summary>
    public sealed record Payments(IReadOnlyList<PixPayment> Pix, IReadOnlyList<PixRefundNotice> Refunds) : PixWebhookReading;
}

/// <summary>
/// Port: reads the provider's webhook, checking it really comes from the provider. How it is signed and shaped is
/// the provider's, so this belongs with its adapter.
/// </summary>
public interface IPixWebhookReader
{
    PixWebhookReading Read(string body, string? timestamp, string? signature);
}

/// <summary>
/// Port: the payment notifications already taken. Recording one inside the transaction that applies it is what
/// makes a repeated webhook (the provider retrying, or the same one twice at once) have no effect.
/// </summary>
public interface IPixNotificationLog
{
    /// <summary>
    /// Records the Pix, heard of through <paramref name="source"/>; false if its end-to-end id had already been
    /// recorded, in which case the repeat itself is recorded (the Order's timeline shows it was ignored).
    /// </summary>
    Task<bool> RecordAsync(PixPayment pix, DateTimeOffset receivedAt, PixSource source, CancellationToken cancellationToken);
}
