using TicketGate.Application.Abstractions;

namespace TicketGate.Infrastructure.Persistence;

/// <summary>The request's DbContext: one SaveChanges is one transaction.</summary>
internal sealed class UnitOfWork(TicketGateDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
