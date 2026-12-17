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
        await Listings(buyerId).ToListAsync(cancellationToken);

    public Task<TicketListing?> FindListingForBuyerAsync(Guid ticketId, Guid buyerId, CancellationToken cancellationToken) =>
        Listings(buyerId).Where(t => t.Id == ticketId).SingleOrDefaultAsync(cancellationToken);

    private IQueryable<TicketListing> Listings(Guid buyerId) =>
        from ticket in db.Tickets.AsNoTracking()
        join order in db.Orders on ticket.OrderId equals order.Id
        join @event in db.Events on ticket.EventId equals @event.Id
        where ticket.BuyerId == buyerId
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
