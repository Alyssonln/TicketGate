namespace TicketGate.Application.Abstractions;

/// <summary>Port: commits, in one transaction, everything the repositories and the audit log were given.</summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
