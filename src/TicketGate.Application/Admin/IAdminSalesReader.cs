using TicketGate.Application.Payments;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Admin;

/// <summary>How many Tickets of one item of a paid Order were cancelled since (and so are no longer sold).</summary>
public sealed record CancelledTickets(Guid OrderId, Guid TicketTypeId, int Count);

/// <summary>An Event's Orders still holding or having sold stock, for its dashboard.</summary>
public sealed record EventSalesFacts(
    IReadOnlyList<Order> PaidOrders,
    IReadOnlyList<Order> AwaitingPaymentOrders,
    IReadOnlyList<CancelledTickets> CancelledTickets);

/// <summary>Who placed an Order, as the panel names them.</summary>
public sealed record BuyerContact(string Name, string Email);

/// <summary>What narrows the Administrator's list of Orders; null means any.</summary>
/// <param name="Code">Part of the Order's code, ignoring case.</param>
/// <param name="Status">As the Order reads now: one past its Reservation is Expired, swept or not.</param>
public sealed record AdminOrderFilter(Guid? EventId = null, OrderStatus? Status = null, string? Code = null);

/// <summary>An Order of the list, with its Event's and Buyer's names.</summary>
public sealed record AdminOrderRow(Order Order, string EventName, BuyerContact Buyer);

/// <summary>A Pix received for an Order's Charge, the first time it was heard of.</summary>
public sealed record PixReceipt(
    string EndToEndId, decimal Amount, DateTimeOffset PaidAt, DateTimeOffset ReceivedAt, PixSource Source);

/// <summary>The same Pix heard of again, and ignored.</summary>
public sealed record PixRepeat(string EndToEndId, DateTimeOffset ReceivedAt, PixSource Source);

/// <summary>Everything recorded about one Order: the facts its timeline is told from.</summary>
public sealed record AdminOrderFacts(
    Order Order,
    string EventName,
    BuyerContact Buyer,
    IReadOnlyList<PixReceipt> PixReceived,
    IReadOnlyList<PixRepeat> PixRepeated,
    IReadOnlyList<Ticket> Tickets,
    IReadOnlyList<Refund> Refunds);

/// <summary>A Ticket found by the Administrator's search, with its Order's code, Event and Buyer.</summary>
public sealed record AdminTicketRow(Ticket Ticket, string OrderCode, string EventName, BuyerContact Buyer);

/// <summary>
/// Port: what the Administrator's panel reads about sales, across aggregates and accounts. Read only: nothing here
/// changes state.
/// </summary>
public interface IAdminSalesReader
{
    Task<EventSalesFacts> EventSalesAsync(Guid eventId, CancellationToken cancellationToken);

    /// <summary>The newest Orders matching <paramref name="filter"/> (as they read at <paramref name="now"/>), at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<AdminOrderRow>> ListOrdersAsync(
        AdminOrderFilter filter, DateTimeOffset now, int limit, CancellationToken cancellationToken);

    Task<AdminOrderFacts?> FindOrderAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Tickets of the Order with this code, or of the Buyer with this e-mail; both ignore case.</summary>
    Task<IReadOnlyList<AdminTicketRow>> SearchTicketsAsync(
        string? orderCode, string? buyerEmail, CancellationToken cancellationToken);
}
