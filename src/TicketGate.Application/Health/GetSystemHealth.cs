using TicketGate.Application.Abstractions;

namespace TicketGate.Application.Health;

public sealed record GetSystemHealthQuery;

public enum ComponentStatus
{
    Healthy,
    Unhealthy,
}

public sealed record SystemHealth(ComponentStatus Database, DateTimeOffset CheckedAt)
{
    /// <summary>The system is only as healthy as its least healthy component.</summary>
    public ComponentStatus Status => Database;
}

public sealed class GetSystemHealthHandler(IDatabaseHealthProbe database, TimeProvider clock)
    : IQueryHandler<GetSystemHealthQuery, SystemHealth>
{
    public async Task<SystemHealth> HandleAsync(GetSystemHealthQuery query, CancellationToken cancellationToken)
    {
        var databaseStatus = await database.CanConnectAsync(cancellationToken)
            ? ComponentStatus.Healthy
            : ComponentStatus.Unhealthy;

        return new SystemHealth(databaseStatus, clock.GetUtcNow());
    }
}
