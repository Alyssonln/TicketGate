namespace TicketGate.Application.Abstractions;

/// <summary>Port: commits, in one transaction, everything the repositories and the audit log were given.</summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction, committed when it returns and rolled back if it
    /// throws. Conditional UPDATEs and <see cref="SaveChangesAsync"/> inside it all take part. The work may run again
    /// after a transient failure, so it must start from what the database says, not from earlier in-memory state.
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
