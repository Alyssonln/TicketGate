using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Abstractions;

namespace TicketGate.Infrastructure.Persistence;

/// <summary>The request's DbContext: one SaveChanges is one transaction, or several share an explicit one.</summary>
internal sealed class UnitOfWork(TicketGateDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        // Aspire's retrying strategy replays the whole transaction after a transient failure, from a clean slate.
        return db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var result = await work(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        });
    }
}
