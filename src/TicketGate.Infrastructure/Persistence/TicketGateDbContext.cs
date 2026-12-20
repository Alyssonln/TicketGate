using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Auditing;
using TicketGate.Application.Emails;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;
using TicketGate.Infrastructure.Identity;
using TicketGate.Infrastructure.Images;

namespace TicketGate.Infrastructure.Persistence;

/// <summary>The platform's database: the domain's aggregates plus the accounts of ASP.NET Core Identity.</summary>
public sealed class TicketGateDbContext(DbContextOptions<TicketGateDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    /// <summary>Name of the connection string (and of the Aspire database resource).</summary>
    public const string ConnectionStringName = "ticketgate";

    public DbSet<Event> Events => Set<Event>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<Ticket> Tickets => Set<Ticket>();

    public DbSet<Refund> Refunds => Set<Refund>();

    public DbSet<CancellationRequest> CancellationRequests => Set<CancellationRequest>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<OutgoingEmail> OutgoingEmails => Set<OutgoingEmail>();

    /// <summary>The keys that protect the session cookies, where the API keeps them here (<c>Sessions:KeysInDatabase</c>).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    internal DbSet<ImageRecord> Images => Set<ImageRecord>();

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
