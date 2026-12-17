namespace TicketGate.FakePixGateway.Webhooks;

/// <summary>
/// A notification the platform has yet to take: written in the same transaction as the payment, so a crash never
/// loses it, and retried until the platform answers 2xx or the attempts run out.
/// </summary>
internal sealed class OutgoingWebhook
{
    public long Id { get; init; }

    /// <summary>The JSON sent, kept so every attempt sends the same bytes.</summary>
    public required string Body { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }

    /// <summary>Set once the attempts ran out without a 2xx.</summary>
    public DateTimeOffset? GaveUpAt { get; set; }
}
