using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TicketGate.Domain.Events;
using TicketGate.Infrastructure.Identity;

namespace TicketGate.Infrastructure.Persistence;

/// <summary>The platform's database: the domain's aggregates plus the accounts of ASP.NET Core Identity.</summary>
public sealed class TicketGateDbContext(DbContextOptions<TicketGateDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    /// <summary>Name of the connection string (and of the Aspire database resource).</summary>
    public const string ConnectionStringName = "ticketgate";

    public DbSet<Event> Events => Set<Event>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Catalog search ignores accents ("sao paulo" finds "São Paulo").
        builder.HasPostgresExtension("unaccent");
        builder.ApplyConfigurationsFromAssembly(typeof(TicketGateDbContext).Assembly);

        builder.Entity<ApplicationUser>().Property(u => u.Name).HasMaxLength(100);
        builder.Entity<IdentityRole<Guid>>().HasData(IdentityRoleSeed.All);
    }
}
