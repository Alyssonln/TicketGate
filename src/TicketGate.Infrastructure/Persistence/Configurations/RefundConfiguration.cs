using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketGate.Domain;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;

namespace TicketGate.Infrastructure.Persistence.Configurations;

internal sealed class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.ToTable("Refunds");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Ignore(r => r.ProviderId);
        builder.Ignore(r => r.DomainEvents);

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

        // A Ticket's price is given back once: by the cancellation that won (ADR 0002), and this says so too.
        builder.HasIndex(r => r.TicketId).IsUnique().HasFilter("\"TicketId\" IS NOT NULL");
        builder.HasOne<Ticket>().WithMany().HasForeignKey(r => r.TicketId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
