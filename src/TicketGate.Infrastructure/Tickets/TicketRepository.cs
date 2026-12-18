using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Tickets;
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
