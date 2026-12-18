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
        builder.Property(n => n.Source).HasConversion<string>().HasMaxLength(16);
    }
}

internal sealed class PixNotificationRepeatConfiguration : IEntityTypeConfiguration<PixNotificationRepeatRecord>
{
    public void Configure(EntityTypeBuilder<PixNotificationRepeatRecord> builder)
    {
        builder.ToTable("PixNotificationRepeats");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.EndToEndId).HasMaxLength(32);
        builder.Property(r => r.Txid).HasMaxLength(35);
        builder.HasIndex(r => r.Txid);
        builder.Property(r => r.Source).HasConversion<string>().HasMaxLength(16);
    }
}
