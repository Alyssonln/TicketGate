using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Tickets;

namespace TicketGate.Infrastructure.Persistence.Configurations;

internal sealed class CancellationRequestConfiguration : IEntityTypeConfiguration<CancellationRequest>
{
    /// <summary>At most one pending request per Ticket: the Ticket's own transition already says so, and this too.</summary>
    public const string OnePendingPerTicket = "IX_CancellationRequests_TicketId_Pending";

    public void Configure(EntityTypeBuilder<CancellationRequest> builder)
    {
        builder.ToTable("CancellationRequests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Ignore(r => r.DomainEvents);

        builder.Property(r => r.Reason).HasMaxLength(CancellationRequest.MaxReasonLength);
        builder.Property(r => r.RefusalReason).HasMaxLength(CancellationRequest.MaxReasonLength);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);

        builder.HasIndex(r => r.TicketId)
            .IsUnique()
            .HasFilter("\"Status\" = 'Pending'")
            .HasDatabaseName(OnePendingPerTicket);

        // The queue, and the sweep refusing what is pending when its Event starts.
        builder.HasIndex(r => new { r.EventId, r.RequestedAt }).HasFilter("\"Status\" = 'Pending'");

        builder.HasOne<Ticket>().WithMany().HasForeignKey(r => r.TicketId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Event>().WithMany().HasForeignKey(r => r.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}
