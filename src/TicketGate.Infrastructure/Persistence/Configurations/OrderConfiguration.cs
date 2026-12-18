using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketGate.Domain;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;

namespace TicketGate.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <summary>One Order awaiting payment per Buyer and Event: also what settles two simultaneous attempts.</summary>
    public const string OneAwaitingPaymentPerEvent = "IX_Orders_BuyerId_EventId_AwaitingPayment";

    public const string IdempotencyKeyPerBuyer = "IX_Orders_BuyerId_IdempotencyKey";

    public const string UniqueCode = "IX_Orders_Code";

    public const string AwaitingPaymentByExpiry = "IX_Orders_ExpiresAt_AwaitingPayment";

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();

        builder.Property(o => o.Code).HasMaxLength(9);
        builder.HasIndex(o => o.Code).IsUnique().HasDatabaseName(UniqueCode);

        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(o => new { o.BuyerId, o.EventId })
            .IsUnique()
            .HasFilter("\"Status\" = 'AwaitingPayment'")
            .HasDatabaseName(OneAwaitingPaymentPerEvent);

        // The expiry sweep looks for Orders awaiting payment past their Reservation.
        builder.HasIndex(o => o.ExpiresAt)
            .HasFilter("\"Status\" = 'AwaitingPayment'")
            .HasDatabaseName(AwaitingPaymentByExpiry);

        builder.Property(o => o.IdempotencyKey).HasMaxLength(100);
        builder.HasIndex(o => new { o.BuyerId, o.IdempotencyKey })
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL")
            .HasDatabaseName(IdempotencyKeyPerBuyer);

        builder.Property(o => o.PixCopiaECola).HasMaxLength(512);
        builder.Property(o => o.PaidByEndToEndId).HasMaxLength(32);

        builder.HasOne<Event>().WithMany().HasForeignKey(o => o.EventId).OnDelete(DeleteBehavior.Restrict);

        builder.Ignore(o => o.Total);
        builder.Ignore(o => o.ChargeTxid);
        builder.Ignore(o => o.DomainEvents);

        builder.HasMany(o => o.Items).WithOne().HasForeignKey("OrderId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.ToTable("OrderItems");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();

        builder.Property(i => i.TicketTypeName).HasMaxLength(100);
        builder.Property(i => i.UnitPrice)
            .HasConversion(price => price.Amount, amount => Money.Brl(amount))
            .HasPrecision(10, 2);

        // A Ticket Type that was ordered cannot simply disappear: the Orders keep pointing at it.
        builder.HasOne<TicketType>().WithMany().HasForeignKey(i => i.TicketTypeId).OnDelete(DeleteBehavior.Restrict);
    }
}
