namespace TicketGate.FakePixGateway.Refunds;

/// <summary>
/// A Devolução: part or all of a received Pix given back to its payer. It is processing until
/// <see cref="CompletesAt"/> and given back (DEVOLVIDO) from then on, like a real one settling a few seconds later.
/// </summary>
internal sealed class Refund
{
    public long Id { get; init; }

    /// <summary>The Pix being given back.</summary>
    public required string EndToEndId { get; init; }

    /// <summary>The receiver's id for the Devolução, unique per Pix: what makes requesting it idempotent.</summary>
    public required string RefundId { get; init; }

    /// <summary>The Devolução's own id in the instant payment system (SPI): "D" + 31 characters.</summary>
    public required string ReturnId { get; init; }

    public decimal Amount { get; init; }

    public DateTimeOffset RequestedAt { get; init; }

    public DateTimeOffset CompletesAt { get; init; }

    public bool IsDoneAt(DateTimeOffset now) => now >= CompletesAt;
}
