using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Demo;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Tickets;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Demo;

/// <summary>
/// Saves a demo history: the stock its Tickets hold is taken with the same conditional UPDATE a purchase uses
/// (ADR 0002), then its rows are added, with what the platform's own transitions would have written.
/// </summary>
internal sealed class DemoStore(TicketGateDbContext db) : IDemoStore
{
    public async Task<bool> SaveAsync(DemoHistory history, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(history);

        // Units held: every paid unit, less the ones whose cancellation put them back on sale.
        var held = history.Tickets
            .Where(t => !history.CancelledTickets.Contains(t.Id))
            .GroupBy(t => t.TicketTypeId)
            .OrderBy(g => g.Key)
            .Select(g => (TicketTypeId: g.Key, Units: g.Count()))
            .ToList();
        var taken = new List<(Guid TicketTypeId, int Units)>();
        foreach (var (ticketTypeId, units) in held)
        {
            if (await db.Set<TicketType>()
                    .Where(t => t.Id == ticketTypeId && t.Available >= units)
                    .ExecuteUpdateAsync(update => update.SetProperty(t => t.Available, t => t.Available - units), cancellationToken) == 0)
            {
                // Nothing saved means nothing taken either: what the earlier Ticket Types gave goes back.
                foreach (var (givenId, given) in taken)
                {
                    await db.Set<TicketType>()
                        .Where(t => t.Id == givenId)
                        .ExecuteUpdateAsync(update => update.SetProperty(t => t.Available, t => t.Available + given), cancellationToken);
                }

                return false;
            }

            taken.Add((ticketTypeId, units));
        }

        foreach (var order in history.Orders)
        {
            db.Orders.Add(order);
            var entry = db.Entry(order);
            if (history.Paid.TryGetValue(order.Id, out var paid))
            {
                entry.Property(o => o.PaidByEndToEndId).CurrentValue = paid.EndToEndId;
                entry.Property(o => o.EndedAt).CurrentValue = paid.EndedAt;
            }
        }

        foreach (var ticket in history.Tickets)
        {
            db.Tickets.Add(ticket);
            if (history.CancelledTickets.Contains(ticket.Id))
            {
                db.Entry(ticket).Property(t => t.Status).CurrentValue = TicketStatus.Cancelled;
            }
        }

        db.CancellationRequests.AddRange(history.CancellationRequests);
        db.Refunds.AddRange(history.Refunds);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
