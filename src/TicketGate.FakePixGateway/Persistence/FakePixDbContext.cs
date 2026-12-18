using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TicketGate.FakePixGateway.Charges;
using TicketGate.FakePixGateway.Refunds;
using TicketGate.FakePixGateway.Webhooks;

namespace TicketGate.FakePixGateway.Persistence;

/// <summary>The gateway's own database: nothing in it is shared with the platform.</summary>
internal sealed class FakePixDbContext(DbContextOptions<FakePixDbContext> options) : DbContext(options)
{
    /// <summary>Name of the connection string (and of the Aspire database resource).</summary>
    public const string ConnectionStringName = "fakepix";

    public DbSet<Charge> Charges => Set<Charge>();

    public DbSet<OutgoingWebhook> Webhooks => Set<OutgoingWebhook>();

    public DbSet<Refund> Refunds => Set<Refund>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var charge = modelBuilder.Entity<Charge>();
        charge.ToTable("Charges");
        charge.HasKey(c => c.Id);
        charge.Property(c => c.Id).UseIdentityAlwaysColumn();
        charge.Property(c => c.Txid).HasMaxLength(35);
        charge.HasIndex(c => c.Txid).IsUnique();
        charge.Property(c => c.Amount).HasPrecision(12, 2);
        charge.Property(c => c.PayerRequest).HasMaxLength(140);
        charge.Property(c => c.Location).HasMaxLength(77);
        charge.Property(c => c.PixKey).HasMaxLength(77);
        charge.Property(c => c.BrCode).HasMaxLength(512);
        charge.Property(c => c.Status).HasConversion<string>().HasMaxLength(32);
        charge.Property(c => c.EndToEndId).HasMaxLength(32);
        charge.HasIndex(c => c.EndToEndId).IsUnique();

        var refund = modelBuilder.Entity<Refund>();
        refund.ToTable("Refunds");
        refund.HasKey(r => r.Id);
        refund.Property(r => r.Id).UseIdentityAlwaysColumn();
        refund.Property(r => r.EndToEndId).HasMaxLength(32);
        refund.Property(r => r.RefundId).HasMaxLength(35);
        refund.HasIndex(r => new { r.EndToEndId, r.RefundId }).IsUnique();
        refund.Property(r => r.ReturnId).HasMaxLength(32);
        refund.HasIndex(r => r.ReturnId).IsUnique();
        refund.Property(r => r.Amount).HasPrecision(12, 2);

        var webhook = modelBuilder.Entity<OutgoingWebhook>();
        webhook.ToTable("OutgoingWebhooks");
        webhook.HasKey(w => w.Id);
        webhook.Property(w => w.Id).UseIdentityAlwaysColumn();
        // The deliveries still pending, in the order they were queued.
        webhook.HasIndex(w => w.NextAttemptAt).HasFilter("\"DeliveredAt\" IS NULL AND \"GaveUpAt\" IS NULL");
    }
}

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without a host or a database.</summary>
internal sealed class DesignTimeFakePixDbContextFactory : IDesignTimeDbContextFactory<FakePixDbContext>
{
    public FakePixDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<FakePixDbContext>().UseNpgsql("Host=localhost;Database=fakepix").Options);
}
