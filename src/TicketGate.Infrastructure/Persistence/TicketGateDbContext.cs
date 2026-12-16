using Microsoft.EntityFrameworkCore;

namespace TicketGate.Infrastructure.Persistence;

public sealed class TicketGateDbContext(DbContextOptions<TicketGateDbContext> options) : DbContext(options)
{
    /// <summary>Name of the connection string (and of the Aspire database resource).</summary>
    public const string ConnectionStringName = "ticketgate";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TicketGateDbContext).Assembly);
    }
}
