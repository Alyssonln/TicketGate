using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Cancellations;
using TicketGate.Domain.Tickets;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Cancellations;

internal sealed class CancellationRepository(TicketGateDbContext db) : ICancellationRepository
{
    public void Add(CancellationRequest request) => db.CancellationRequests.Add(request);

    public Task<CancellationRequest?> FindAsync(Guid requestId, CancellationToken cancellationToken) =>
        db.CancellationRequests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == requestId, cancellationToken);

    public async Task<IReadOnlyList<PendingCancellation>> ListPendingAsync(CancellationToken cancellationToken)
    {
        // Filtered before the projection: EF cannot translate a filter on what a constructor returns.
        var rows = await (
            from request in db.CancellationRequests.AsNoTracking().Where(r => r.Status == CancellationRequestStatus.Pending)
            join ticket in db.Tickets on request.TicketId equals ticket.Id
            join order in db.Orders on request.OrderId equals order.Id
            join @event in db.Events on request.EventId equals @event.Id
            join buyer in db.Users on request.BuyerId equals buyer.Id
            orderby request.RequestedAt, request.Id
            select new
            {
                request.Id,
                request.TicketId,
                request.OrderId,
                OrderCode = order.Code,
                request.EventId,
                EventName = @event.Name,
                EventStartsAt = @event.Schedule.StartsAt,
                TimeZone = @event.Schedule.TimeZoneId,
                ticket.TicketTypeId,
                ticket.TicketTypeName,
                BuyerName = buyer.Name,
                BuyerEmail = buyer.Email,
                ticket.HolderName,
                request.Reason,
                request.RequestedAt,
            }).ToListAsync(cancellationToken);

        // The unit price the Order froze, which is what goes back.
        var orderIds = rows.Select(r => r.OrderId).Distinct().ToList();
        var prices = (await db.Orders.AsNoTracking()
                .Where(o => orderIds.Contains(o.Id))
                .SelectMany(o => o.Items.Select(i => new { OrderId = o.Id, i.TicketTypeId, i.UnitPrice }))
                .ToListAsync(cancellationToken))
            .ToDictionary(p => (p.OrderId, p.TicketTypeId), p => p.UnitPrice.Amount);

        return
        [
            .. rows.Select(r => new PendingCancellation(
                r.Id,
                r.TicketId,
                r.OrderId,
                r.OrderCode,
                r.EventId,
                r.EventName,
                r.EventStartsAt,
                r.TimeZone,
                r.TicketTypeName,
                prices[(r.OrderId, r.TicketTypeId)],
                r.BuyerName,
                r.BuyerEmail ?? "",
                r.HolderName,
                r.Reason,
                r.RequestedAt)),
        ];
    }

    public async Task<IReadOnlyList<CancellationRequest>> ListPendingOfStartedEventsAsync(
        DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        await (
            from request in db.CancellationRequests.AsNoTracking()
            join @event in db.Events on request.EventId equals @event.Id
            where request.Status == CancellationRequestStatus.Pending && @event.Schedule.StartsAt <= now
            orderby request.RequestedAt, request.Id
            select request).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CancellationRequest>> ListLatestForTicketsAsync(
        IReadOnlyCollection<Guid> ticketIds, CancellationToken cancellationToken)
    {
        var ids = ticketIds.ToList();
        var requests = await db.CancellationRequests.AsNoTracking()
            .Where(r => ids.Contains(r.TicketId))
            .ToListAsync(cancellationToken);
        return [.. requests.GroupBy(r => r.TicketId).Select(g => g.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id).First())];
    }

    public async Task<bool> DecideAsync(CancellationRequest decided, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decided);

        if (decided.Status == CancellationRequestStatus.Pending)
        {
            throw new ArgumentException("Only a decided request is recorded as such.", nameof(decided));
        }

        return await db.CancellationRequests
            .Where(r => r.Id == decided.Id && r.Status == CancellationRequestStatus.Pending)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(r => r.Status, decided.Status)
                    .SetProperty(r => r.DecidedAt, decided.DecidedAt)
                    .SetProperty(r => r.DecidedBy, decided.DecidedBy)
                    .SetProperty(r => r.RefusalReason, decided.RefusalReason),
                cancellationToken) == 1;
    }
}
