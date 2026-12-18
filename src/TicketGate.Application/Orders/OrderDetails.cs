using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;

namespace TicketGate.Application.Orders;

/// <summary>
/// An Order as its Buyer sees it, with what the checkout shows: the Event, the items, the total and the Pix
/// Charge. Awaiting payment past its expiry, it reads as <see cref="OrderStatus.Expired"/>.
/// </summary>
public sealed record OrderDetails(
    Guid Id,
    string Code,
    OrderStatus Status,
    Guid EventId,
    string EventName,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset EventStartsAt,
    IReadOnlyList<OrderItemDetails> Items,
    decimal Total,
    DateTimeOffset ExpiresAt,
    OrderCharge? Charge,
    OrderRefund? Refund)
{
    /// <param name="refund">The Order's Devolução, if a Pix arrived after it ended.</param>
    public static OrderDetails From(Order order, Event @event, DateTimeOffset now, Refund? refund = null)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(@event);

        var status = order.Status == OrderStatus.AwaitingPayment && order.IsExpiredAt(now) ? OrderStatus.Expired : order.Status;
        return new OrderDetails(
            order.Id,
            order.Code,
            status,
            @event.Id,
            @event.Name,
            @event.Venue.Name,
            @event.Venue.City,
            @event.Venue.State,
            @event.Schedule.TimeZoneId,
            @event.Schedule.StartsAt,
            [
                .. order.Items.Select(i => new OrderItemDetails(
                    i.TicketTypeId, i.TicketTypeName, i.UnitPrice.Amount, i.Quantity, i.UnitPrice.Amount * i.Quantity)),
            ],
            order.Total.Amount,
            order.ExpiresAt,
            order is { PixCopiaECola: { } brCode, ChargeExpiresAt: { } chargeExpiresAt }
                ? new OrderCharge(brCode, chargeExpiresAt)
                : null,
            refund is null ? null : new OrderRefund(refund.Amount.Amount, refund.Status, refund.RequestedAt, refund.CompletedAt));
    }
}

/// <summary>An item of the Order, at its frozen unit price.</summary>
public sealed record OrderItemDetails(Guid TicketTypeId, string TicketTypeName, decimal UnitPrice, int Quantity, decimal Subtotal);

/// <summary>
/// A Pix that arrived after the Order ended, being given back in full: <see cref="RefundStatus.Requested"/> until the
/// provider confirms it (Completed), or Failed if it turned it down.
/// </summary>
public sealed record OrderRefund(decimal Amount, RefundStatus Status, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt);

/// <summary>The Pix Charge: the "copia e cola" (also what the QR encodes) and until when it can be paid.</summary>
public sealed record OrderCharge(string PixCopiaECola, DateTimeOffset ExpiresAt);
