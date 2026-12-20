using Microsoft.EntityFrameworkCore;
using Npgsql;
using TicketGate.Application.Orders;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Tickets;
using TicketGate.Infrastructure.Persistence;
using TicketGate.Infrastructure.Persistence.Configurations;

namespace TicketGate.Infrastructure.Orders;

/// <summary>
/// Orders and their stock. Stock moves only through conditional UPDATEs in the same transaction as the Order's
/// change (ADR 0002): <c>Available &gt;= n</c> to take, a status transition that must win to give back.
/// </summary>
internal sealed class OrderRepository(TicketGateDbContext db) : IOrderRepository
{
    public Task<PlacementOutcome> PlaceAsync(Order order, CancellationToken cancellationToken) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // Always in the same order, so two Orders taking the same Ticket Types never wait on each other in a cycle.
            foreach (var item in order.Items.OrderBy(i => i.TicketTypeId))
            {
                var taken = await db.Set<TicketType>()
                    .Where(t => t.Id == item.TicketTypeId && t.Available >= item.Quantity)
                    .ExecuteUpdateAsync(
                        update => update.SetProperty(t => t.Available, t => t.Available - item.Quantity),
                        cancellationToken);

                if (taken == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return (PlacementOutcome)new PlacementOutcome.OutOfStock(await RemainingAsync(order, cancellationToken));
                }
            }

            db.Orders.Add(order);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            } unique)
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return unique.ConstraintName switch
                {
                    OrderConfiguration.OneAwaitingPaymentPerEvent => new PlacementOutcome.PendingExists(),
                    OrderConfiguration.IdempotencyKeyPerBuyer => new PlacementOutcome.DuplicateRequest(),
                    OrderConfiguration.UniqueCode => new PlacementOutcome.CodeTaken(),
                    _ => throw new InvalidOperationException($"Unexpected unique violation on {unique.ConstraintName}.", exception),
                };
            }

            await transaction.CommitAsync(cancellationToken);
            return new PlacementOutcome.Placed();
        });

    public async Task<bool> SaveChargeAsync(Order order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);

        return await db.Orders
            .Where(o => o.Id == order.Id && o.Status == OrderStatus.AwaitingPayment)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(o => o.PixCopiaECola, order.PixCopiaECola)
                    .SetProperty(o => o.ChargeIssuedAt, order.ChargeIssuedAt)
                    .SetProperty(o => o.ChargeExpiresAt, order.ChargeExpiresAt)
                    .SetProperty(o => o.ExpiresAt, order.ExpiresAt),
                cancellationToken) == 1;
    }

    public Task<Order?> FindAsync(Guid orderId, CancellationToken cancellationToken) =>
        Orders().SingleOrDefaultAsync(o => o.Id == orderId, cancellationToken);

    public async Task<bool> MarkPaidAsync(
        Guid orderId, DateTimeOffset paidAt, string endToEndId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.AwaitingPayment && o.ExpiresAt > paidAt)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(o => o.Status, OrderStatus.Paid)
                    .SetProperty(o => o.PaidAt, paidAt)
                    .SetProperty(o => o.PaidByEndToEndId, endToEndId)
                    .SetProperty(o => o.EndedAt, now),
                cancellationToken) == 1;

    public Task<Order?> FindForBuyerAsync(Guid orderId, Guid buyerId, CancellationToken cancellationToken) =>
        Orders().SingleOrDefaultAsync(o => o.Id == orderId && o.BuyerId == buyerId, cancellationToken);

    public Task<Order?> FindByIdempotencyKeyAsync(Guid buyerId, string idempotencyKey, CancellationToken cancellationToken) =>
        Orders().SingleOrDefaultAsync(o => o.BuyerId == buyerId && o.IdempotencyKey == idempotencyKey, cancellationToken);

    public Task<Order?> FindAwaitingPaymentAsync(Guid buyerId, Guid eventId, CancellationToken cancellationToken) =>
        Orders().SingleOrDefaultAsync(
            o => o.BuyerId == buyerId && o.EventId == eventId && o.Status == OrderStatus.AwaitingPayment,
            cancellationToken);

    public async Task<int> CountTicketsOwnedAsync(Guid buyerId, Guid eventId, CancellationToken cancellationToken) =>
        await db.Tickets.CountAsync(
            t => t.BuyerId == buyerId && t.EventId == eventId
                && (t.Status == TicketStatus.Valid || t.Status == TicketStatus.CheckedIn
                    || t.Status == TicketStatus.CancellationRequested),
            cancellationToken);

    public Task<bool> HasPaidOrdersAsync(Guid eventId, CancellationToken cancellationToken) =>
        db.Orders.AnyAsync(o => o.EventId == eventId && o.Status == OrderStatus.Paid, cancellationToken);

    public async Task<IReadOnlySet<Guid>> ListOrderedTicketTypesAsync(Guid eventId, CancellationToken cancellationToken) =>
        (await db.Orders
            .Where(o => o.EventId == eventId)
            .SelectMany(o => o.Items)
            .Select(i => i.TicketTypeId)
            .Distinct()
            .ToListAsync(cancellationToken)).ToHashSet();

    public async Task<IReadOnlyList<Order>> ListOverdueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        await Overdue(now).Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Order>> ListOverdueReservingAsync(
        IReadOnlyCollection<Guid> ticketTypeIds, DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        await Overdue(now)
            .Where(o => o.Items.Any(i => ticketTypeIds.Contains(i.TicketTypeId)))
            .Take(limit)
            .ToListAsync(cancellationToken);

    public Task<bool> CancelAsync(Guid orderId, DateTimeOffset now, CancellationToken cancellationToken) =>
        EndAsync(orderId, OrderStatus.Cancelled, o => o.ExpiresAt > now, now, cancellationToken);

    public Task<bool> ExpireAsync(Guid orderId, DateTimeOffset now, CancellationToken cancellationToken) =>
        EndAsync(orderId, OrderStatus.Expired, o => (o.ChargeExpiresAt ?? o.ExpiresAt) <= now, now, cancellationToken);

    /// <summary>
    /// Ends an Order awaiting payment and gives its stock back, in one transaction. The status change is the
    /// guard: of two callers (a Buyer giving up, the expiry, a payment) only the one that changes the row moves stock.
    /// </summary>
    private Task<bool> EndAsync(
        Guid orderId,
        OrderStatus to,
        System.Linq.Expressions.Expression<Func<Order, bool>> when,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Inside the caller's transaction (a late Pix expiring its Order), it is part of that one.
        if (db.Database.CurrentTransaction is not null)
        {
            return EndInTransactionAsync(orderId, to, when, now, cancellationToken);
        }

        return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var ended = await EndInTransactionAsync(orderId, to, when, now, cancellationToken);
            if (ended)
            {
                await transaction.CommitAsync(cancellationToken);
            }
            else
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return ended;
        });
    }

    private async Task<bool> EndInTransactionAsync(
        Guid orderId,
        OrderStatus to,
        System.Linq.Expressions.Expression<Func<Order, bool>> when,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var ended = await db.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.AwaitingPayment)
            .Where(when)
            .ExecuteUpdateAsync(
                update => update.SetProperty(o => o.Status, to).SetProperty(o => o.EndedAt, now), cancellationToken);
        if (ended == 0)
        {
            return false;
        }

        var items = await db.Orders
            .Where(o => o.Id == orderId)
            .SelectMany(o => o.Items)
            .Select(i => new { i.TicketTypeId, i.Quantity })
            .ToListAsync(cancellationToken);

        foreach (var item in items.OrderBy(i => i.TicketTypeId))
        {
            await db.Set<TicketType>()
                .Where(t => t.Id == item.TicketTypeId)
                .ExecuteUpdateAsync(
                    update => update.SetProperty(t => t.Available, t => t.Available + item.Quantity),
                    cancellationToken);
        }

        return true;
    }

    private IQueryable<Order> Orders() => db.Orders.AsNoTracking().Include(o => o.Items);

    /// <summary>Awaiting payment past the Reservation's end (as <see cref="Order.IsExpiredAt"/>), oldest first.</summary>
    private IQueryable<Order> Overdue(DateTimeOffset now) =>
        Orders().Where(o => o.Status == OrderStatus.AwaitingPayment && o.ExpiresAt <= now).OrderBy(o => o.ExpiresAt);

    private async Task<IReadOnlyList<RemainingStock>> RemainingAsync(Order order, CancellationToken cancellationToken)
    {
        var ids = order.Items.Select(i => i.TicketTypeId).ToList();
        var stock = await db.Set<TicketType>()
            .AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new RemainingStock(t.Id, t.Name, t.Available))
            .ToListAsync(cancellationToken);

        return [.. order.Items.Select(i => stock.Single(s => s.TicketTypeId == i.TicketTypeId))];
    }
}
