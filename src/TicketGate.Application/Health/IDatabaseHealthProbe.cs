namespace TicketGate.Application.Health;

/// <summary>Port: answers whether the platform's database is reachable right now.</summary>
public interface IDatabaseHealthProbe
{
    Task<bool> CanConnectAsync(CancellationToken cancellationToken);
}
