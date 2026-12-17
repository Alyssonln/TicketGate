using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Tickets;

namespace TicketGate.Infrastructure.Persistence.Configurations;

internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("Tickets");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.TicketTypeName).HasMaxLength(100);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(24);

        builder.Property(t => t.HolderName).HasMaxLength(Ticket.MaxHolderNameLength);
        builder.Property(t => t.HolderCpf)
            .HasConversion(cpf => cpf!.Digits, digits => Cpf.FromStored(digits))
            .HasMaxLength(11)
            .IsFixedLength();

        // A scan looks the Ticket up by its token's hash (Check-in, issue #34).
        builder.Property(t => t.TokenHash).HasMaxLength(32);
        builder.HasIndex(t => t.TokenHash).IsUnique();

        builder.HasIndex(t => new { t.BuyerId, t.EventId });

        builder.HasOne<Order>().WithMany().HasForeignKey(t => t.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Event>().WithMany().HasForeignKey(t => t.EventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TicketType>().WithMany().HasForeignKey(t => t.TicketTypeId).OnDelete(DeleteBehavior.Restrict);
    }
}
