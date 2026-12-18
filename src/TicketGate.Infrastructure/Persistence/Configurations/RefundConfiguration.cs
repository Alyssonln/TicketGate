using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketGate.Domain;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;

namespace TicketGate.Infrastructure.Persistence.Configurations;

internal sealed class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.ToTable("Refunds");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Ignore(r => r.ProviderId);

        builder.Property(r => r.EndToEndId).HasMaxLength(32);
        // A late Pix is given back once, in full. (Other reasons, as cancelled Tickets, may give back parts of one Pix.)
        builder.HasIndex(r => r.EndToEndId).IsUnique().HasFilter("\"Reason\" = 'LatePix'");

        builder.Property(r => r.Amount)
            .HasConversion(amount => amount.Amount, amount => Money.Brl(amount))
            .HasPrecision(12, 2);
        builder.Property(r => r.Reason).HasConversion<string>().HasMaxLength(24);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);

        // The refund sweep looks for the ones still requested.
        builder.HasIndex(r => r.RequestedAt).HasFilter("\"Status\" = 'Requested'");
        builder.HasIndex(r => r.OrderId);

        builder.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
