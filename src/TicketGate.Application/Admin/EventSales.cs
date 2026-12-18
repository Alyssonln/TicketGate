using TicketGate.Application.Abstractions;
using TicketGate.Application.Catalog;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Admin;

/// <summary>
/// An Event's sales as its dashboard shows them, per Ticket Type and in total. <see cref="Sold"/> counts Tickets
/// still sold (a cancelled one is not), <see cref="Reserved"/> the units Orders awaiting payment hold right now, and
/// <see cref="Available"/> what a Buyer could still order: a Reservation past its end counts as available, swept or
/// not. <see cref="Revenue"/> is what the sold Tickets were paid. <see cref="Daily"/> runs from the first day with a
/// sale to the last, by the day at the venue when the Pix was paid, days without sales included.
/// </summary>
public sealed record EventSales(
    Guid EventId,
    string EventName,
    string TimeZone,
    int Sold,
    int Reserved,
    int Available,
    decimal Revenue,
    IReadOnlyList<TicketTypeSales> TicketTypes,
    IReadOnlyList<DailySales> Daily);

public sealed record TicketTypeSales(
    Guid Id, string Name, decimal Price, int Capacity, int Sold, int Reserved, int Available, decimal Revenue);

/// <summary>Tickets paid on one day at the venue and still sold (a cancelled one is taken off its day), and their revenue.</summary>
public sealed record DailySales(DateOnly Date, int Tickets, decimal Revenue);

public sealed record GetEventSalesQuery(Guid EventId);

/// <summary>The dashboard of an Event; null when there is no such Event.</summary>
public sealed class GetEventSalesHandler(IEventRepository events, IAdminSalesReader reader, TimeProvider clock)
    : IQueryHandler<GetEventSalesQuery, EventSales?>
{
    public async Task<EventSales?> HandleAsync(GetEventSalesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await events.FindAsync(query.EventId, cancellationToken) is not { } @event)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var facts = await reader.EventSalesAsync(@event.Id, cancellationToken);

        var types = @event.TicketTypes
            .OrderBy(t => t.Price.Amount)
            .ThenBy(t => t.Name, StringComparer.Ordinal)
            .ThenBy(t => t.Id)
            .Select(t => SalesOf(t, facts, now))
            .ToList();

        return new EventSales(
            @event.Id,
            @event.Name,
            @event.Schedule.TimeZoneId,
            types.Sum(t => t.Sold),
            types.Sum(t => t.Reserved),
            types.Sum(t => t.Available),
            types.Sum(t => t.Revenue),
            types,
            Daily(facts, BrazilianTimeZones.Find(@event.Schedule.TimeZoneId)));
    }

    private static TicketTypeSales SalesOf(TicketType type, EventSalesFacts facts, DateTimeOffset now)
    {
        var ofType = facts.PaidOrders
            .SelectMany(o => StillSold(o, facts.CancelledTickets))
            .Where(s => s.TicketTypeId == type.Id)
            .ToList();
        var sold = ofType.Sum(s => s.Quantity);
        var revenue = ofType.Sum(s => s.Revenue);

        var reserved = 0;
        var overdue = 0;
        foreach (var order in facts.AwaitingPaymentOrders)
        {
            var quantity = order.Items.Where(i => i.TicketTypeId == type.Id).Sum(i => i.Quantity);
            if (order.IsExpiredAt(now))
            {
                overdue += quantity;
            }
            else
            {
                reserved += quantity;
            }
        }

        // The stock still counts an overdue Reservation until it is swept; a Buyer ordering now would free it.
        return new TicketTypeSales(
            type.Id, type.Name, type.Price.Amount, type.Capacity, sold, reserved, type.Available + overdue, revenue);
    }

    /// <summary>The units of each item of a paid Order that are still sold (its cancelled Tickets taken off).</summary>
    private static IEnumerable<(Guid TicketTypeId, int Quantity, decimal Revenue)> StillSold(
        Order order, IReadOnlyList<CancelledTickets> cancelledTickets) =>
        order.Items.Select(item =>
        {
            var quantity = item.Quantity - cancelledTickets
                .Where(c => c.OrderId == order.Id && c.TicketTypeId == item.TicketTypeId)
                .Sum(c => c.Count);
            return (item.TicketTypeId, quantity, quantity * item.UnitPrice.Amount);
        });

    private static List<DailySales> Daily(EventSalesFacts facts, TimeZoneInfo timeZone)
    {
        var byDay = facts.PaidOrders
            .GroupBy(o => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(o.PaidAt!.Value, timeZone).DateTime))
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var sold = g.SelectMany(o => StillSold(o, facts.CancelledTickets)).ToList();
                    return new DailySales(g.Key, sold.Sum(s => s.Quantity), sold.Sum(s => s.Revenue));
                });

        if (byDay.Count == 0)
        {
            return [];
        }

        var days = new List<DailySales>();
        for (var day = byDay.Keys.Min(); day <= byDay.Keys.Max(); day = day.AddDays(1))
        {
            days.Add(byDay.GetValueOrDefault(day) ?? new DailySales(day, 0, 0m));
        }

        return days;
    }
}
