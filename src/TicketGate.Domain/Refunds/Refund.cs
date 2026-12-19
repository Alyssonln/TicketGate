using TicketGate.Domain.Orders;

namespace TicketGate.Domain.Refunds;

/// <summary>Requested → Completed | Failed; Completed and Failed are final.</summary>
public enum RefundStatus
{
    Requested,
    Completed,
    Failed,
}

/// <summary>Why the money goes back.</summary>
public enum RefundReason
{
    /// <summary>
    /// A Pix arrived for an Order no longer awaiting payment (expired, given up, or somehow paid already): it paid
    /// nothing, so all of it goes back.
    /// </summary>
    LatePix,

    /// <summary>A Ticket of a paid Order was cancelled (request approved, or by an Administrator): its unit price goes back.</summary>
    TicketCancelled,
}

/// <summary>
/// Aggregate root: a Devolução, money of a received Pix given back to the Buyer who paid it, through the Pix provider.
/// It is recorded with whatever made it due, in one transaction, then asked of the provider; status changes are
/// conditional UPDATEs (ADR 0002), so a webhook and a sweep reporting the same outcome move it once.
/// </summary>
public sealed class Refund
{
    private readonly List<IDomainEvent> _domainEvents = [];

    private Refund()
    {
        EndToEndId = null!;
        Amount = null!;
    }

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid BuyerId { get; private set; }

    /// <summary>The cancelled Ticket whose price goes back, for <see cref="RefundReason.TicketCancelled"/>.</summary>
    public Guid? TicketId { get; private set; }

    /// <summary>The Pix given back.</summary>
    public string EndToEndId { get; private set; }

    public Money Amount { get; private set; }
    public RefundReason Reason { get; private set; }
    public RefundStatus Status { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>When the provider gave it back, once it is <see cref="RefundStatus.Completed"/>.</summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>What happened to it since it was loaded, for the dispatcher to hand on.</summary>
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    /// <summary>Its id at the Pix provider (BACEN's Devolução id): its own id in hex, 32 characters.</summary>
    public string ProviderId => Id.ToString("N");

    /// <summary>The id of the Refund with this provider id (<see cref="ProviderId"/> read back); null if none could.</summary>
    public static Guid? IdFromProviderId(string providerId) =>
        Guid.TryParseExact(providerId, "N", out var id) ? id : null;

    /// <summary>
    /// The provider gave it back at <paramref name="completedAt"/>: Completed, and <see cref="RefundCompleted"/> is
    /// raised. Only a requested Refund completes; the database applies the same rule as a conditional UPDATE, so a
    /// webhook and a sweep reporting it at once complete it once.
    /// </summary>
    public void Complete(DateTimeOffset completedAt)
    {
        if (Status != RefundStatus.Requested)
        {
            throw new DomainException($"Refund {Id} is {Status}; only a requested Refund completes.");
        }

        Status = RefundStatus.Completed;
        CompletedAt = completedAt;
        _domainEvents.Add(new RefundCompleted(this));
    }

    /// <summary>Gives back <paramref name="amount"/> reais of a Pix that arrived for <paramref name="order"/> after it ended.</summary>
    public static Refund OfLatePix(Order order, string endToEndId, decimal amount, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentException.ThrowIfNullOrWhiteSpace(endToEndId);

        if (amount <= 0)
        {
            throw new DomainException("A Refund gives back a positive amount.");
        }

        return new Refund
        {
            Id = Guid.CreateVersion7(now),
            OrderId = order.Id,
            BuyerId = order.BuyerId,
            EndToEndId = endToEndId,
            Amount = Money.Brl(amount),
            Reason = RefundReason.LatePix,
            Status = RefundStatus.Requested,
            RequestedAt = now,
        };
    }

    /// <summary>
    /// Gives back the unit price of <paramref name="ticket"/>, cancelled, out of <paramref name="endToEndId"/>, the
    /// Pix that paid its Order (a part of it: the provider takes several Devoluções of one Pix, up to what it paid).
    /// </summary>
    public static Refund OfCancelledTicket(Order order, Tickets.Ticket ticket, string endToEndId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentException.ThrowIfNullOrWhiteSpace(endToEndId);

        if (ticket.OrderId != order.Id)
        {
            throw new DomainException("A Ticket is given back only from its own Order's Pix.");
        }

        var item = order.Items.Single(i => i.TicketTypeId == ticket.TicketTypeId);
        return new Refund
        {
            Id = Guid.CreateVersion7(now),
            OrderId = order.Id,
            BuyerId = order.BuyerId,
            TicketId = ticket.Id,
            EndToEndId = endToEndId,
            Amount = item.UnitPrice,
            Reason = RefundReason.TicketCancelled,
            Status = RefundStatus.Requested,
            RequestedAt = now,
        };
    }
}
