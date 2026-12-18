using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Admin;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Tickets;
using TicketGate.Infrastructure.Payments;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Admin;

/// <summary>The panel's reads, straight from the tables (no tracking): Orders, Tickets, Pix and the accounts.</summary>
internal sealed class AdminSalesReader(TicketGateDbContext db) : IAdminSalesReader
{
    public async Task<EventSalesFacts> EventSalesAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var orders = await Orders()
            .Where(o => o.EventId == eventId
                && (o.Status == OrderStatus.Paid || o.Status == OrderStatus.AwaitingPayment))
            .ToListAsync(cancellationToken);

        var cancelled = await db.Tickets
            .AsNoTracking()
            .Where(t => t.EventId == eventId && t.Status == TicketStatus.Cancelled)
            .GroupBy(t => new { t.OrderId, t.TicketTypeId })
            .Select(g => new CancelledTickets(g.Key.OrderId, g.Key.TicketTypeId, g.Count()))
            .ToListAsync(cancellationToken);

        return new EventSalesFacts(
            [.. orders.Where(o => o.Status == OrderStatus.Paid)],
            [.. orders.Where(o => o.Status == OrderStatus.AwaitingPayment)],
            cancelled);
    }

    public async Task<IReadOnlyList<AdminOrderRow>> ListOrdersAsync(
        AdminOrderFilter filter, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var orders = Orders();
        if (filter.EventId is { } eventId)
        {
            orders = orders.Where(o => o.EventId == eventId);
        }

        // As the Order reads now: past its Reservation, one still awaiting payment is expired.
        orders = filter.Status switch
        {
            OrderStatus.AwaitingPayment => orders.Where(o => o.Status == OrderStatus.AwaitingPayment && o.ExpiresAt > now),
            OrderStatus.Expired => orders.Where(o => o.Status == OrderStatus.Expired
                || (o.Status == OrderStatus.AwaitingPayment && o.ExpiresAt <= now)),
            { } status => orders.Where(o => o.Status == status),
            null => orders,
        };

        if (filter.Code is { } code)
        {
            // Codes are upper case; the pattern's own wildcards are taken literally.
            var pattern = "%" + code.ToUpperInvariant().Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            orders = orders.Where(o => EF.Functions.Like(o.Code, pattern));
        }

        var found = await orders
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

        var eventNames = await EventNamesAsync([.. found.Select(o => o.EventId)], cancellationToken);
        var buyers = await BuyersAsync([.. found.Select(o => o.BuyerId)], cancellationToken);
        return [.. found.Select(o => new AdminOrderRow(o, eventNames[o.EventId], buyers[o.BuyerId]))];
    }

    public async Task<AdminOrderFacts?> FindOrderAsync(Guid orderId, CancellationToken cancellationToken)
    {
        if (await Orders().SingleOrDefaultAsync(o => o.Id == orderId, cancellationToken) is not { } order)
        {
            return null;
        }

        var txid = order.ChargeTxid;
        var received = await db.Set<PixNotificationRecord>()
            .AsNoTracking()
            .Where(n => n.Txid == txid)
            .OrderBy(n => n.ReceivedAt)
            .Select(n => new PixReceipt(n.EndToEndId, n.Amount, n.PaidAt, n.ReceivedAt, n.Source))
            .ToListAsync(cancellationToken);
        var repeated = await db.Set<PixNotificationRepeatRecord>()
            .AsNoTracking()
            .Where(r => r.Txid == txid)
            .OrderBy(r => r.ReceivedAt)
            .Select(r => new PixRepeat(r.EndToEndId, r.ReceivedAt, r.Source))
            .ToListAsync(cancellationToken);
        var tickets = await db.Tickets.AsNoTracking().Where(t => t.OrderId == orderId).ToListAsync(cancellationToken);
        var refunds = await db.Refunds.AsNoTracking().Where(r => r.OrderId == orderId).ToListAsync(cancellationToken);

        var eventNames = await EventNamesAsync([order.EventId], cancellationToken);
        var buyers = await BuyersAsync([order.BuyerId], cancellationToken);
        return new AdminOrderFacts(
            order, eventNames[order.EventId], buyers[order.BuyerId], received, repeated, tickets, refunds);
    }

    public async Task<IReadOnlyList<AdminTicketRow>> SearchTicketsAsync(
        string? orderCode, string? buyerEmail, CancellationToken cancellationToken)
    {
        var tickets = db.Tickets.AsNoTracking();
        if (orderCode is not null)
        {
            // Codes are kept in upper case.
            var code = orderCode.ToUpperInvariant();
            tickets = tickets.Where(t => db.Orders.Any(o => o.Id == t.OrderId && o.Code == code));
        }

        if (buyerEmail is not null)
        {
            // Identity keeps e-mails normalised to upper case, which is what makes them unique.
            var normalized = buyerEmail.ToUpperInvariant();
            tickets = tickets.Where(t => db.Users.Any(u => u.Id == t.BuyerId && u.NormalizedEmail == normalized));
        }

        var found = await tickets
            .OrderBy(t => t.OrderId)
            .ThenBy(t => t.IssuedAt)
            .ThenBy(t => t.Id)
            .ToListAsync(cancellationToken);

        var orderIds = found.Select(t => t.OrderId).Distinct().ToList();
        var codes = await db.Orders
            .AsNoTracking()
            .Where(o => orderIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, o => o.Code, cancellationToken);
        var eventNames = await EventNamesAsync([.. found.Select(t => t.EventId)], cancellationToken);
        var buyers = await BuyersAsync([.. found.Select(t => t.BuyerId)], cancellationToken);

        return [.. found.Select(t => new AdminTicketRow(t, codes[t.OrderId], eventNames[t.EventId], buyers[t.BuyerId]))];
    }

    private IQueryable<Order> Orders() => db.Orders.AsNoTracking().Include(o => o.Items);

    private async Task<Dictionary<Guid, string>> EventNamesAsync(
        IReadOnlyCollection<Guid> eventIds, CancellationToken cancellationToken)
    {
        var ids = eventIds.Distinct().ToList();
        return await db.Events
            .AsNoTracking()
            .Where(e => ids.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => e.Name, cancellationToken);
    }

    /// <summary>The Buyers' names and e-mails; an account that is gone reads as such.</summary>
    private async Task<Dictionary<Guid, BuyerContact>> BuyersAsync(
        IReadOnlyCollection<Guid> buyerIds, CancellationToken cancellationToken)
    {
        var ids = buyerIds.Distinct().ToList();
        var found = await db.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.Name, u.Email })
            .ToListAsync(cancellationToken);

        var buyers = found.ToDictionary(u => u.Id, u => new BuyerContact(u.Name, u.Email ?? ""));
        foreach (var id in ids.Where(id => !buyers.ContainsKey(id)))
        {
            buyers[id] = new BuyerContact("Conta removida", "");
        }

        return buyers;
    }
}
