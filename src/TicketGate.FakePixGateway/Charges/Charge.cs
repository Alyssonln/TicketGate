namespace TicketGate.FakePixGateway.Charges;

/// <summary>
/// The state of a Charge's record, as BACEN names it. "Expired" is not one: a Charge past its expiry stays
/// <see cref="Active"/> and simply cannot be paid any more.
/// </summary>
internal enum ChargeStatus
{
    Active,
    Completed,
    RemovedByReceiver,
    RemovedByPsp,
}

/// <summary>A Charge ("cob" in BACEN's Pix API): an amount the receiver asks for, paid at most once, before it expires.</summary>
internal sealed class Charge
{
    /// <summary>Also the id of its location ("loc.id").</summary>
    public long Id { get; init; }

    /// <summary>Chosen by the receiver (the platform), unique: what makes creating a Charge idempotent.</summary>
    public required string Txid { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
    public int ExpiresInSeconds { get; init; }

    /// <summary><see cref="CreatedAt"/> plus <see cref="ExpiresInSeconds"/>, kept so the database can compare it.</summary>
    public DateTimeOffset ExpiresAt { get; init; }

    public decimal Amount { get; init; }
    public string? PayerRequest { get; init; }

    /// <summary>The URL (without https://) of the payload a payer's bank would fetch; what the BR Code points at.</summary>
    public required string Location { get; init; }

    public required string PixKey { get; init; }
    public required string BrCode { get; init; }

    public ChargeStatus Status { get; set; }

    /// <summary>The Pix that paid it: its id in the instant payment system (SPI), unique.</summary>
    public string? EndToEndId { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public bool IsExpiredAt(DateTimeOffset now) => now >= ExpiresAt;
}
