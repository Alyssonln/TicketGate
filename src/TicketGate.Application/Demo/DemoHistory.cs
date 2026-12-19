using TicketGate.Application.Tickets;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Demo;

/// <summary>
/// A demo Buyer's past, put together in memory with the domain's own rules, at the instants given (the demo's history
/// happened before today): Orders paid or expired, their Tickets, a Holder, a Check-in, cancellation requests and
/// their decisions, Devoluções. <see cref="IDemoStore"/> then saves it as it stands, with the stock it took.
/// </summary>
/// <remarks>
/// What only a conditional UPDATE records in the running platform (which Pix paid an Order, when it ended, a Ticket
/// cancelled by an approved request) has no domain method; it is kept here for the store to write.
/// </remarks>
public sealed class DemoHistory(ITicketTokens tokens)
{
    /// <summary>The Charge's lifetime and the Reservation's margin, as the platform's defaults.</summary>
    private static readonly TimeSpan ChargeLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ReservationMargin = TimeSpan.FromMinutes(2);

    private readonly List<Order> _orders = [];
    private readonly List<Ticket> _tickets = [];
    private readonly List<CancellationRequest> _requests = [];
    private readonly List<Refund> _refunds = [];
    private readonly Dictionary<Guid, (string EndToEndId, DateTimeOffset EndedAt)> _paid = [];
    private readonly HashSet<Guid> _cancelledTickets = [];

    public IReadOnlyList<Order> Orders => _orders;
    public IReadOnlyList<Ticket> Tickets => _tickets;
    public IReadOnlyList<CancellationRequest> CancellationRequests => _requests;
    public IReadOnlyList<Refund> Refunds => _refunds;

    /// <summary>The Pix that paid each paid Order, and when the platform recorded it.</summary>
    public IReadOnlyDictionary<Guid, (string EndToEndId, DateTimeOffset EndedAt)> Paid => _paid;

    /// <summary>Tickets cancelled by an approved request (their units are back on sale).</summary>
    public IReadOnlySet<Guid> CancelledTickets => _cancelledTickets;

    /// <summary>
    /// <paramref name="quantity"/> Tickets of <paramref name="ticketType"/> ordered at <paramref name="placedAt"/> and
    /// paid a few minutes later; returns the Tickets.
    /// </summary>
    public IReadOnlyList<Ticket> Buy(Guid buyerId, Event @event, TicketType ticketType, int quantity, DateTimeOffset placedAt)
    {
        var order = Place(buyerId, @event, ticketType, quantity, placedAt);
        var paidAt = placedAt.AddMinutes(3);
        order.MarkPaid(paidAt);
        _paid[order.Id] = (EndToEndIdFor(order), paidAt.AddSeconds(2));

        var issued = new List<Ticket>();
        foreach (var item in order.Items)
        {
            for (var unit = 0; unit < item.Quantity; unit++)
            {
                var id = Guid.CreateVersion7(paidAt);
                var ticket = Ticket.Issue(id, order, item, tokens.TokenFor(id, 1), paidAt.AddSeconds(2));
                issued.Add(ticket);
            }
        }

        _tickets.AddRange(issued);
        return issued;
    }

    /// <summary>An Order placed at <paramref name="placedAt"/> that nobody paid: it expired with its Reservation.</summary>
    public Order PlaceAndLetExpire(Guid buyerId, Event @event, TicketType ticketType, int quantity, DateTimeOffset placedAt)
    {
        var order = Place(buyerId, @event, ticketType, quantity, placedAt);
        // Swept a minute after its Reservation ended (Expire records when, as the sweep would).
        order.Expire(order.ExpiresAt.AddMinutes(1));
        return order;
    }

    public static void NameHolder(Ticket ticket, Event @event, string name, Cpf? cpf, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ticket.SetHolder(name, cpf, @event, at);
    }

    /// <summary>Let in at the door at <paramref name="at"/> by <paramref name="administratorId"/>.</summary>
    public static void CheckIn(Ticket ticket, Event @event, DateTimeOffset at, Guid administratorId)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ticket.CheckIn(@event, at, TimeSpan.FromHours(3), administratorId);
    }

    /// <summary>The Buyer asks to cancel <paramref name="ticket"/>; the request waits for an Administrator.</summary>
    public CancellationRequest AskToCancel(Ticket ticket, Event @event, string? reason, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var request = ticket.RequestCancellation(@event, reason, at);
        _requests.Add(request);
        return request;
    }

    /// <summary>
    /// The request is approved at <paramref name="decidedAt"/>: its Ticket is cancelled, and the unit price is given
    /// back, the provider completing the Devolução at <paramref name="refundedAt"/>.
    /// </summary>
    public Refund Approve(CancellationRequest request, Ticket ticket, Guid administratorId, DateTimeOffset decidedAt, DateTimeOffset refundedAt)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(ticket);

        request.Approve(administratorId, decidedAt);
        _cancelledTickets.Add(ticket.Id);
        var order = _orders.Single(o => o.Id == ticket.OrderId);
        var refund = Refund.OfCancelledTicket(order, ticket, _paid[order.Id].EndToEndId, decidedAt);
        refund.Complete(refundedAt);
        _refunds.Add(refund);
        return refund;
    }

    private Order Place(Guid buyerId, Event @event, TicketType ticketType, int quantity, DateTimeOffset placedAt)
    {
        var order = Order.Place(
            buyerId,
            @event,
            [new OrderItemRequest(ticketType, quantity)],
            OrderCode.New(),
            idempotencyKey: null,
            placedAt,
            placedAt + ChargeLifetime + ReservationMargin);
        order.AttachCharge(
            $"00020101021226demo{order.ChargeTxid}6304DEMO", placedAt + ChargeLifetime, ReservationMargin, placedAt.AddSeconds(1));
        _orders.Add(order);
        return order;
    }

    /// <summary>A BACEN-shaped end-to-end id (32 characters) that is this Order's alone.</summary>
    private static string EndToEndIdFor(Order order) => "E00000000" + order.Id.ToString("N")[..23].ToUpperInvariant();
}

/// <summary>Port: saves a demo history as it stands, taking the stock its Tickets hold, in the caller's transaction.</summary>
public interface IDemoStore
{
    /// <summary>False, with nothing saved, when some Ticket Type has fewer units left than the history holds.</summary>
    Task<bool> SaveAsync(DemoHistory history, CancellationToken cancellationToken);
}
