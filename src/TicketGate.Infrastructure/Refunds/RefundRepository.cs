using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Refunds;
using TicketGate.Domain.Refunds;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Refunds;

internal sealed class RefundRepository(TicketGateDbContext db) : IRefundRepository
{
    public void Add(Refund refund) => db.Refunds.Add(refund);

    public Task<Refund?> FindAsync(Guid refundId, CancellationToken cancellationToken) =>
        db.Refunds.AsNoTracking().SingleOrDefaultAsync(r => r.Id == refundId, cancellationToken);

    public Task<Refund?> FindLatePixRefundAsync(Guid orderId, CancellationToken cancellationToken) =>
        db.Refunds.AsNoTracking()
            .Where(r => r.OrderId == orderId && r.Reason == RefundReason.LatePix)
            .OrderByDescending(r => r.RequestedAt)
            .ThenByDescending(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Refund>> ListForTicketsAsync(
        IReadOnlyCollection<Guid> ticketIds, CancellationToken cancellationToken)
    {
        var ids = ticketIds.Cast<Guid?>().ToList();
        return await db.Refunds.AsNoTracking().Where(r => ids.Contains(r.TicketId)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Refund>> ListRequestedAsync(
        DateTimeOffset requestedBy, int limit, CancellationToken cancellationToken) =>
        await db.Refunds.AsNoTracking()
            .Where(r => r.Status == RefundStatus.Requested && r.RequestedAt <= requestedBy)
            .OrderBy(r => r.RequestedAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<bool> CompleteAsync(Guid refundId, DateTimeOffset completedAt, CancellationToken cancellationToken) =>
        await db.Refunds
            .Where(r => r.Id == refundId && r.Status == RefundStatus.Requested)
            .ExecuteUpdateAsync(
                update => update.SetProperty(r => r.Status, RefundStatus.Completed).SetProperty(r => r.CompletedAt, completedAt),
                cancellationToken) == 1;

    public async Task<bool> FailAsync(Guid refundId, CancellationToken cancellationToken) =>
        await db.Refunds
            .Where(r => r.Id == refundId && r.Status == RefundStatus.Requested)
            .ExecuteUpdateAsync(update => update.SetProperty(r => r.Status, RefundStatus.Failed), cancellationToken) == 1;
}
