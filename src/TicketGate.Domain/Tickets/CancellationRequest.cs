namespace TicketGate.Domain.Tickets;

/// <summary>Pending → Approved | Refused; both are final.</summary>
public enum CancellationRequestStatus
{
    Pending,
    Approved,
    Refused,
}

/// <summary>
/// Aggregate root: a Buyer's request to cancel one of their Tickets (Solicitação de Cancelamento), which takes effect
/// only when an Administrator approves it. Refused, the Ticket is Valid again; it is also refused, by nobody, when its
/// Event starts. Status changes are conditional UPDATEs in the database (ADR 0002): of two Administrators deciding at
/// once, one wins.
/// </summary>
public sealed class CancellationRequest
{
    public const int MaxReasonLength = 500;

    private readonly List<IDomainEvent> _domainEvents = [];

    private CancellationRequest()
    {
    }

    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid BuyerId { get; private set; }
    public Guid EventId { get; private set; }

    /// <summary>Why the Buyer asks, if they said.</summary>
    public string? Reason { get; private set; }

    public CancellationRequestStatus Status { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>The Administrator who decided; null when the Event starting refused it.</summary>
    public Guid? DecidedBy { get; private set; }

    /// <summary>Why it was refused, told to the Buyer.</summary>
    public string? RefusalReason { get; private set; }

    /// <summary>What happened to it since it was loaded, for the dispatcher to hand on.</summary>
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    internal static CancellationRequest For(Ticket ticket, string? reason, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(now),
        TicketId = ticket.Id,
        OrderId = ticket.OrderId,
        BuyerId = ticket.BuyerId,
        EventId = ticket.EventId,
        Reason = Trimmed(reason, "A cancellation reason"),
        Status = CancellationRequestStatus.Pending,
        RequestedAt = now,
    };

    /// <summary>
    /// An Administrator approves it: its Ticket is cancelled and its unit price given back. Raises
    /// <see cref="CancellationRequestDecided"/>, dispatched once the database records the decision.
    /// </summary>
    public void Approve(Guid administratorId, DateTimeOffset now)
    {
        EnsurePending();
        Status = CancellationRequestStatus.Approved;
        DecidedBy = administratorId;
        DecidedAt = now;
        _domainEvents.Add(new CancellationRequestDecided(this));
    }

    /// <summary>
    /// Refused, with a reason the Buyer reads: by an Administrator, or (<paramref name="administratorId"/> null) by
    /// the Event starting. Its Ticket is Valid again. Raises <see cref="CancellationRequestDecided"/>.
    /// </summary>
    public void Refuse(Guid? administratorId, string reason, DateTimeOffset now)
    {
        EnsurePending();
        RefusalReason = Trimmed(reason, "A refusal reason") ?? throw new DomainException("A refusal needs a reason.");
        Status = CancellationRequestStatus.Refused;
        DecidedBy = administratorId;
        DecidedAt = now;
        _domainEvents.Add(new CancellationRequestDecided(this));
    }

    internal static string? Trimmed(string? text, string what)
    {
        var trimmed = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        return trimmed is { Length: > MaxReasonLength }
            ? throw new DomainException($"{what} has at most {MaxReasonLength} characters.")
            : trimmed;
    }

    private void EnsurePending()
    {
        if (Status != CancellationRequestStatus.Pending)
        {
            throw new DomainException($"The cancellation request is already {Status}.");
        }
    }
}
