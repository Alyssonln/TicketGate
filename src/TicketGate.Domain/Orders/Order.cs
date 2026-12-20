using TicketGate.Domain.Events;

namespace TicketGate.Domain.Orders;

/// <summary>
/// Awaiting payment, an Order is the Reservation: its stock stays reserved until <see cref="Order.ExpiresAt"/>.
/// Paid, Expired and Cancelled are final.
/// </summary>
public enum OrderStatus
{
    AwaitingPayment,
    Paid,
    Expired,
    Cancelled,
}

/// <summary>An item a Buyer asks for: how many Tickets of one Ticket Type.</summary>
public sealed record OrderItemRequest(TicketType TicketType, int Quantity);

/// <summary>
/// Aggregate root: a Buyer's intention to buy Tickets of one Event, paid by a single Charge. Stock changes and
/// status transitions are conditional UPDATEs in the database (ADR 0002), never in-memory edits of this entity.
/// </summary>
public sealed class Order
{
    private readonly List<OrderItem> _items = [];
    private readonly List<IDomainEvent> _domainEvents = [];

    private Order()
    {
        Code = null!;
    }

    public Guid Id { get; private set; }
    public Guid BuyerId { get; private set; }
    public Guid EventId { get; private set; }

    /// <summary>What the Buyer reads and quotes, e.g. TG-7K3Q9X.</summary>
    public string Code { get; private set; }

    public OrderStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the Reservation ends: the Charge's expiry plus a margin for a Pix already on its way.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>The Buyer's key for "this same attempt": a retry with it gets this Order back.</summary>
    public string? IdempotencyKey { get; private set; }

    /// <summary>The Pix "copia e cola" of its Charge, once the Gateway issued it.</summary>
    public string? PixCopiaECola { get; private set; }

    public DateTimeOffset? ChargeExpiresAt { get; private set; }

    /// <summary>When the Gateway issued its Charge, by the platform's clock.</summary>
    public DateTimeOffset? ChargeIssuedAt { get; private set; }

    /// <summary>When its Pix was paid, once it is <see cref="OrderStatus.Paid"/>.</summary>
    public DateTimeOffset? PaidAt { get; private set; }

    /// <summary>The end-to-end id of the Pix that paid it: what a cancelled Ticket's price is given back from.</summary>
    public string? PaidByEndToEndId { get; private set; }

    /// <summary>
    /// When the platform recorded that it stopped awaiting payment (paid, expired or given up), by its own clock. The
    /// transition in the database sets it, with the status.
    /// </summary>
    public DateTimeOffset? EndedAt { get; private set; }

    public IReadOnlyList<OrderItem> Items => _items;

    /// <summary>What happened to it since it was loaded, for the dispatcher to hand on.</summary>
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    public Money Total => Money.Brl(_items.Sum(i => i.UnitPrice.Amount * i.Quantity));

    /// <summary>The Charge's id at the Gateway: this Order's id in hex (32 characters, as BACEN's txid allows).</summary>
    public string ChargeTxid => Id.ToString("N");

    /// <summary>The id of the Order whose Charge has this txid (<see cref="ChargeTxid"/> read back); null if none could.</summary>
    public static Guid? IdFromChargeTxid(string txid) =>
        Guid.TryParseExact(txid, "N", out var id) ? id : null;

    public static Order Place(
        Guid buyerId,
        Event @event,
        IReadOnlyList<OrderItemRequest> items,
        string code,
        string? idempotencyKey,
        DateTimeOffset now,
        DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(@event);
        ArgumentNullException.ThrowIfNull(items);

        if (items.Count == 0)
        {
            throw new DomainException("An Order needs at least one Ticket.");
        }

        if (items.Select(i => i.TicketType.Id).Distinct().Count() != items.Count)
        {
            throw new DomainException("A Ticket Type appears only once in an Order.");
        }

        var order = new Order
        {
            Id = Guid.CreateVersion7(now),
            BuyerId = buyerId,
            EventId = @event.Id,
            Code = code,
            Status = OrderStatus.AwaitingPayment,
            CreatedAt = now,
            ExpiresAt = expiresAt,
            IdempotencyKey = idempotencyKey,
        };

        foreach (var item in items)
        {
            if (!@event.TicketTypes.Contains(item.TicketType))
            {
                throw new DomainException("An Order only has Ticket Types of its Event.");
            }

            if (item.Quantity < 1)
            {
                throw new DomainException("Each item of an Order needs at least one Ticket.");
            }

            order._items.Add(new OrderItem(Guid.CreateVersion7(now), item.TicketType, item.Quantity));
        }

        return order;
    }

    /// <summary>
    /// Its Pix arrived, paid at <paramref name="paidAt"/>: the Order is paid and <see cref="OrderPaid"/> is raised, so
    /// its Tickets are issued. Only an Order awaiting payment whose Reservation had not ended can be paid; a later Pix
    /// is refunded instead. The database applies the same rule as a conditional UPDATE, which is what settles a race.
    /// </summary>
    public void MarkPaid(DateTimeOffset paidAt)
    {
        if (Status != OrderStatus.AwaitingPayment)
        {
            throw new DomainException($"Order {Code} is {Status}; only an Order awaiting payment can be paid.");
        }

        if (IsExpiredAt(paidAt))
        {
            throw new DomainException($"The Reservation of Order {Code} had ended when its Pix was paid.");
        }

        Status = OrderStatus.Paid;
        PaidAt = paidAt;
        _domainEvents.Add(new OrderPaid(this));
    }

    /// <summary>
    /// Its Charge expired at or before <paramref name="now"/> without payment: the Order is Expired and
    /// <see cref="OrderExpired"/> is raised. Left alone, it waits for its Reservation to end (<see cref="IsExpiredAt"/>);
    /// its Buyer ordering again ends it sooner. The database applies the same rule as a conditional UPDATE, which is what
    /// settles a race with a payment, the Buyer giving up or another sweep.
    /// </summary>
    public void Expire(DateTimeOffset now)
    {
        if (Status != OrderStatus.AwaitingPayment)
        {
            throw new DomainException($"Order {Code} is {Status}; only an Order awaiting payment expires.");
        }

        if (!IsChargeExpiredAt(now))
        {
            throw new DomainException($"The Charge of Order {Code} has not expired yet.");
        }

        Status = OrderStatus.Expired;
        EndedAt = now;
        _domainEvents.Add(new OrderExpired(this));
    }

    /// <summary>Awaiting payment past its expiry, the Order is expired even before anything records it.</summary>
    public bool IsExpiredAt(DateTimeOffset now) => now >= ExpiresAt;

    /// <summary>
    /// Whether its Charge can no longer be paid. The Reservation may outlive it by a margin, for a Pix already on its
    /// way (<see cref="AttachCharge"/>).
    /// </summary>
    public bool IsChargeExpiredAt(DateTimeOffset now) => now >= (ChargeExpiresAt ?? ExpiresAt);

    /// <summary>How the Order reads at <paramref name="now"/>: awaiting payment past its Reservation, it is Expired.</summary>
    public OrderStatus StatusAt(DateTimeOffset now) =>
        Status == OrderStatus.AwaitingPayment && IsExpiredAt(now) ? OrderStatus.Expired : Status;

    /// <summary>
    /// Keeps the Charge the Gateway issued for this Order (one per Order; it is never issued again). The Reservation
    /// ends <paramref name="reservationMargin"/> after the Charge, by the Gateway's own account of when that is. The
    /// Order is then placed for good, and <see cref="OrderPlaced"/> is raised.
    /// </summary>
    public void AttachCharge(
        string pixCopiaECola, DateTimeOffset expiresAt, TimeSpan reservationMargin, DateTimeOffset issuedAt)
    {
        if (string.IsNullOrWhiteSpace(pixCopiaECola))
        {
            throw new DomainException("A Charge needs its Pix copia e cola.");
        }

        PixCopiaECola = pixCopiaECola;
        ChargeIssuedAt = issuedAt;
        ChargeExpiresAt = expiresAt;
        ExpiresAt = expiresAt + reservationMargin;
        _domainEvents.Add(new OrderPlaced(this));
    }
}

/// <summary>A quantity of one Ticket Type in an Order, at the unit price it had when the Order was placed.</summary>
public sealed class OrderItem
{
    private OrderItem()
    {
        TicketTypeName = null!;
        UnitPrice = null!;
    }

    internal OrderItem(Guid id, TicketType ticketType, int quantity)
    {
        Id = id;
        TicketTypeId = ticketType.Id;
        TicketTypeName = ticketType.Name;
        UnitPrice = ticketType.Price;
        Quantity = quantity;
    }

    public Guid Id { get; private set; }
    public Guid TicketTypeId { get; private set; }

    /// <summary>The Ticket Type's name when the Order was placed.</summary>
    public string TicketTypeName { get; private set; }

    public Money UnitPrice { get; private set; }
    public int Quantity { get; private set; }
}
