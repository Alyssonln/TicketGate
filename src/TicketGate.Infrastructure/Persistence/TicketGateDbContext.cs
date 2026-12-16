using Microsoft.EntityFrameworkCore;
using TicketGate.Domain.Events;

namespace TicketGate.Infrastructure.Persistence;

public sealed class TicketGateDbContext(DbContextOptions<TicketGateDbContext> options) : DbContext(options)
{
    /// <summary>Name of the connection string (and of the Aspire database resource).</summary>
    public const string ConnectionStringName = "ticketgate";

    public DbSet<Event> Events => Set<Event>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Catalog search ignores accents ("sao paulo" finds "São Paulo").
        modelBuilder.HasPostgresExtension("unaccent");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TicketGateDbContext).Assembly);
    }
}
