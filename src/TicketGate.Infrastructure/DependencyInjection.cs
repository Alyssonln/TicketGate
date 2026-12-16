using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TicketGate.Application.Catalog;
using TicketGate.Application.Health;
using TicketGate.Infrastructure.Catalog;
using TicketGate.Infrastructure.Health;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence (PostgreSQL via EF Core, with Aspire's retries, health check and telemetry)
    /// and the adapters behind the Application's ports.
    /// </summary>
    public static IHostApplicationBuilder AddInfrastructure(this IHostApplicationBuilder builder)
    {
        builder.AddNpgsqlDbContext<TicketGateDbContext>(TicketGateDbContext.ConnectionStringName);

        builder.Services.AddScoped<IDatabaseHealthProbe, DatabaseHealthProbe>();
        builder.Services.AddScoped<IEventRepository, EventRepository>();

        return builder;
    }
}
