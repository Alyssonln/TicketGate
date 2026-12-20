using TicketGate.Domain.Orders;

namespace TicketGate.Application.Orders;

/// <summary>How many units of a Ticket Type are left, told to a Buyer who asked for more.</summary>
public sealed record RemainingStock(Guid TicketTypeId, string Name, int Available);

/// <summary>What happened when an Order tried to take its stock.</summary>
public abstract record PlacementOutcome
{
    private PlacementOutcome()
    {
    }

    /// <summary>The Order and its stock were saved together.</summary>
    public sealed record Placed : PlacementOutcome;

    /// <summary>Some Ticket Type had too few units: nothing was taken.</summary>
    public sealed record OutOfStock(IReadOnlyList<RemainingStock> Remaining) : PlacementOutcome;

    /// <summary>The Buyer already had an Order awaiting payment for this Event (placed at the same moment).</summary>
    public sealed record PendingExists : PlacementOutcome;

    /// <summary>The Buyer already used this idempotency key (the same request, at the same moment).</summary>
    public sealed record DuplicateRequest : PlacementOutcome;

    /// <summary>Another Order has this code; draw another one.</summary>
    public sealed record CodeTaken : PlacementOutcome;
}

/// <summary>
/// Port: Orders and the stock they reserve. Taking and returning stock happen with the status change, in one
/// transaction, through conditional UPDATEs (ADR 0002): only the caller that wins a transition moves stock.
/// </summary>
public interface IOrderRepository
{
    /// <summary>
    /// Takes each item's units (all or none, Ticket Types in id order) and saves the Order, in one transaction.
    /// </summary>
    Task<PlacementOutcome> PlaceAsync(Order order, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps the Charge attached to the Order, with the Reservation's end that follows from it, if the Order is still
    /// awaiting payment; false when it is not (the Buyer gave it up meanwhile).
    /// </summary>
    Task<bool> SaveChargeAsync(Order order, CancellationToken cancellationToken);

    Task<Order?> FindAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>
    /// Awaiting payment → Paid, if it is still awaiting payment and its Reservation had not ended at
    /// <paramref name="paidAt"/>, by the Pix <paramref name="endToEndId"/>; <paramref name="now"/> is when the platform
    /// records it. False when it had (expired, given up): another transition got there first.
    /// </summary>
    Task<bool> MarkPaidAsync(
        Guid orderId, DateTimeOffset paidAt, string endToEndId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The Order if it is this Buyer's; another Buyer's is as good as missing.</summary>
    Task<Order?> FindForBuyerAsync(Guid orderId, Guid buyerId, CancellationToken cancellationToken);

    Task<Order?> FindByIdempotencyKeyAsync(Guid buyerId, string idempotencyKey, CancellationToken cancellationToken);

    /// <summary>The Buyer's Order awaiting payment for this Event (at most one), expired or not.</summary>
    Task<Order?> FindAwaitingPaymentAsync(Guid buyerId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>
    /// Tickets the Buyer holds for this Event, for the purchase limit: Valid, CheckedIn or CancellationRequested.
    /// </summary>
    Task<int> CountTicketsOwnedAsync(Guid buyerId, Guid eventId, CancellationToken cancellationToken);

    /// <summary>
    /// Awaiting payment → Cancelled, returning its stock, if it is still awaiting payment and not expired at
    /// <paramref name="now"/>. False when another transition got there first.
    /// </summary>
    Task<bool> CancelAsync(Guid orderId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Whether any Order of the Event has been paid (its date and place are then what Buyers paid for).</summary>
    Task<bool> HasPaidOrdersAsync(Guid eventId, CancellationToken cancellationToken);

    /// <summary>The Event's Ticket Types that any Order has items of, whatever became of the Order.</summary>
    Task<IReadOnlySet<Guid>> ListOrderedTicketTypesAsync(Guid eventId, CancellationToken cancellationToken);

    /// <summary>Orders still awaiting payment whose Reservation ended by <paramref name="now"/>, oldest first.</summary>
    Task<IReadOnlyList<Order>> ListOverdueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Orders still awaiting payment, past their Reservation at <paramref name="now"/>, that reserve units of any of
    /// <paramref name="ticketTypeIds"/>: whose Reservations may have the Tickets another Buyer is asking for.
    /// </summary>
    Task<IReadOnlyList<Order>> ListOverdueReservingAsync(
        IReadOnlyCollection<Guid> ticketTypeIds, DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Awaiting payment → Expired, returning its stock, if its Charge expired by <paramref name="now"/> (as
    /// <see cref="Order.IsChargeExpiredAt"/>; whether to wait for the Reservation's margin is up to the caller).
    /// </summary>
    Task<bool> ExpireAsync(Guid orderId, DateTimeOffset now, CancellationToken cancellationToken);
}
