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

    public IReadOnlyList<OrderItem> Items => _items;

    public Money Total => Money.Brl(_items.Sum(i => i.UnitPrice.Amount * i.Quantity));

    /// <summary>The Charge's id at the Gateway: this Order's id in hex (32 characters, as BACEN's txid allows).</summary>
    public string ChargeTxid => Id.ToString("N");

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

    /// <summary>Awaiting payment past its expiry, the Order is expired even before anything records it.</summary>
    public bool IsExpiredAt(DateTimeOffset now) => now >= ExpiresAt;

    /// <summary>
    /// Keeps the Charge the Gateway issued for this Order (one per Order; it is never issued again). The Reservation
    /// ends <paramref name="reservationMargin"/> after the Charge, by the Gateway's own account of when that is.
    /// </summary>
    public void AttachCharge(string pixCopiaECola, DateTimeOffset expiresAt, TimeSpan reservationMargin)
    {
        if (string.IsNullOrWhiteSpace(pixCopiaECola))
        {
            throw new DomainException("A Charge needs its Pix copia e cola.");
        }

        PixCopiaECola = pixCopiaECola;
        ChargeExpiresAt = expiresAt;
        ExpiresAt = expiresAt + reservationMargin;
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
