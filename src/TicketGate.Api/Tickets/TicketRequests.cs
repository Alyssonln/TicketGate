namespace TicketGate.Api.Tickets;

/// <summary>Who will use a Ticket. Both are optional: a blank name clears it; see <see cref="Cpf"/> for the CPF.</summary>
public sealed record SetTicketHolderRequest
{
    /// <summary>The Holder's name, up to 100 characters.</summary>
    public string? Name { get; init; }

    /// <summary>
    /// The Holder's CPF, with or without dots and dash; its check digits must be right. Null (or absent) keeps the
    /// current one; empty removes it.
    /// </summary>
    public string? Cpf { get; init; }
}

/// <summary>Why the Buyer asks to cancel a Ticket; optional, up to 500 characters.</summary>
public sealed record RequestTicketCancellationRequest
{
    public string? Reason { get; init; }
}
