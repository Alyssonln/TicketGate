using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Tickets;
using TicketGate.Domain.Events;
using TicketGate.Domain.Tickets;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Tickets;

internal sealed class TicketRepository(TicketGateDbContext db) : ITicketRepository
{
    public void Add(Ticket ticket) => db.Tickets.Add(ticket);

    public Task<Ticket?> FindForBuyerAsync(Guid ticketId, Guid buyerId, CancellationToken cancellationToken) =>
        db.Tickets.SingleOrDefaultAsync(t => t.Id == ticketId && t.BuyerId == buyerId, cancellationToken);

    public Task<Ticket?> FindByTokenAsync(string token, CancellationToken cancellationToken)
    {
        var hash = Ticket.HashToken(token);
        return db.Tickets.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
    }

    public async Task<IReadOnlyList<TicketListing>> ListForBuyerAsync(Guid buyerId, CancellationToken cancellationToken) =>
        await Listings(db.Tickets.Where(t => t.BuyerId == buyerId)).ToListAsync(cancellationToken);

    // Filtered before the projection: EF cannot translate a filter on what a constructor returns.
    public Task<TicketListing?> FindListingForBuyerAsync(Guid ticketId, Guid buyerId, CancellationToken cancellationToken) =>
        Listings(db.Tickets.Where(t => t.Id == ticketId && t.BuyerId == buyerId)).SingleOrDefaultAsync(cancellationToken);

    public Task<Ticket?> FindAsync(Guid ticketId, CancellationToken cancellationToken) =>
        db.Tickets.AsNoTracking().SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

    public async Task<bool> ChangeStatusAsync(
        Guid ticketId, TicketStatus current, TicketStatus target, CancellationToken cancellationToken)
    {
        if (target == TicketStatus.Cancelled)
        {
            throw new ArgumentException("Cancelling also returns stock: use CancelAsync.", nameof(target));
        }

        return await db.Tickets
            .Where(t => t.Id == ticketId && t.Status == current)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.Status, target), cancellationToken) == 1;
    }

    /// <summary>
    /// The status change is the guard (ADR 0002): only the caller that moves the row returns the unit, so two
    /// cancellations of the same Ticket at once give one unit back.
    /// </summary>
    public async Task<bool> CancelAsync(Guid ticketId, TicketStatus from, CancellationToken cancellationToken)
    {
        var cancelled = await db.Tickets
            .Where(t => t.Id == ticketId && t.Status == from)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.Status, TicketStatus.Cancelled), cancellationToken);
        if (cancelled == 0)
        {
            return false;
        }

        var ticketTypeId = await db.Tickets.Where(t => t.Id == ticketId).Select(t => t.TicketTypeId).SingleAsync(cancellationToken);
        await db.Set<TicketType>()
            .Where(t => t.Id == ticketTypeId)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.Available, t => t.Available + 1), cancellationToken);
        return true;
    }

    public async Task<bool> CheckInAsync(
        Guid ticketId, Guid eventId, byte[] tokenHash, DateTimeOffset now, Guid administratorId, CancellationToken cancellationToken) =>
        await db.Tickets
            .Where(t => t.Id == ticketId && t.EventId == eventId && t.Status == TicketStatus.Valid && t.TokenHash == tokenHash)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(t => t.Status, TicketStatus.CheckedIn)
                    .SetProperty(t => t.CheckedInAt, now)
                    .SetProperty(t => t.CheckedInBy, administratorId),
                cancellationToken) == 1;

    private IQueryable<TicketListing> Listings(IQueryable<Ticket> tickets) =>
        from ticket in tickets.AsNoTracking()
        join order in db.Orders on ticket.OrderId equals order.Id
        join @event in db.Events on ticket.EventId equals @event.Id
        orderby @event.Schedule.StartsAt, ticket.Id
        select new TicketListing(
            ticket.Id,
            ticket.QrVersion,
            ticket.Status,
            order.Code,
            @event.Id,
            @event.Name,
            @event.Venue.Name,
            @event.Venue.City,
            @event.Venue.State,
            @event.Schedule.TimeZoneId,
            @event.Schedule.StartsAt,
            ticket.TicketTypeName,
            ticket.HolderName,
            ticket.HolderCpf,
            ticket.CheckedInAt);
}
