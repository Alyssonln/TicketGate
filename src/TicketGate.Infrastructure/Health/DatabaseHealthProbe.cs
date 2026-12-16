using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Health;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Health;

/// <summary>
/// Opens one connection, deliberately outside EF Core's retrying execution strategy:
/// a health check must report "down" within seconds, not after a minute of retries.
/// The timeout is real wall-clock time on purpose (not <see cref="TimeProvider"/>): it bounds actual I/O.
/// </summary>
internal sealed class DatabaseHealthProbe(TicketGateDbContext db) : IDatabaseHealthProbe
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    public async Task<bool> CanConnectAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        var connection = db.Database.GetDbConnection();
        try
        {
            await connection.OpenAsync(timeout.Token);
            return true;
        }
        catch (DbException)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            await connection.CloseAsync();
        }
    }
}
