using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketGate.Infrastructure.Payments;

namespace TicketGate.Infrastructure.Persistence.Configurations;

internal sealed class PixNotificationConfiguration : IEntityTypeConfiguration<PixNotificationRecord>
{
    public void Configure(EntityTypeBuilder<PixNotificationRecord> builder)
    {
        builder.ToTable("PixNotifications");
        builder.HasKey(n => n.EndToEndId);
        builder.Property(n => n.EndToEndId).HasMaxLength(32);
        builder.Property(n => n.Txid).HasMaxLength(35);
        builder.HasIndex(n => n.Txid);
        builder.Property(n => n.Amount).HasPrecision(10, 2);
    }
}
