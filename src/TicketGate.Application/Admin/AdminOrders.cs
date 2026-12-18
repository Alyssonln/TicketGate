using TicketGate.Application.Abstractions;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Admin;

/// <summary>
/// An Order as the Administrator's list shows it. <see cref="Status"/> is how it reads now: awaiting payment past its
/// Reservation, it is Expired even before the sweep records it.
/// </summary>
public sealed record AdminOrderListItem(
    Guid Id,
    string Code,
    OrderStatus Status,
    Guid EventId,
    string EventName,
    string BuyerName,
    string BuyerEmail,
    int Tickets,
    decimal Total,
    DateTimeOffset CreatedAt);

public sealed record ListAdminOrdersQuery(AdminOrderFilter Filter);

/// <summary>The newest Orders matching the filter, at most <see cref="Limit"/>.</summary>
public sealed class ListAdminOrdersHandler(IAdminSalesReader reader, TimeProvider clock)
    : IQueryHandler<ListAdminOrdersQuery, IReadOnlyList<AdminOrderListItem>>
{
    public const int Limit = 100;

    public async Task<IReadOnlyList<AdminOrderListItem>> HandleAsync(
        ListAdminOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var now = clock.GetUtcNow();
        var filter = query.Filter with { Code = string.IsNullOrWhiteSpace(query.Filter.Code) ? null : query.Filter.Code.Trim() };
        var rows = await reader.ListOrdersAsync(filter, now, Limit, cancellationToken);

        return
        [
            .. rows.Select(r => new AdminOrderListItem(
                r.Order.Id,
                r.Order.Code,
                r.Order.StatusAt(now),
                r.Order.EventId,
                r.EventName,
                r.Buyer.Name,
                r.Buyer.Email,
                r.Order.Items.Sum(i => i.Quantity),
                r.Order.Total.Amount,
                r.Order.CreatedAt)),
        ];
    }
}
