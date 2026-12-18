using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketGate.Domain;
using TicketGate.Domain.Events;

namespace TicketGate.Infrastructure.Persistence.Configurations;

internal sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.ToTable("Events");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.Name).HasMaxLength(200);
        builder.Property(e => e.Description).HasMaxLength(5000);
        builder.Property(e => e.Category).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.Status).HasConversion<string>().HasMaxLength(16);
        // No foreign key to Images: the cover lives behind the image storage port, which may move out of the database.
        builder.Property(e => e.CoverImageId);

        builder.ComplexProperty(e => e.Venue, venue =>
        {
            venue.Property(v => v.Name).HasColumnName("VenueName").HasMaxLength(200);
            venue.Property(v => v.City).HasColumnName("City").HasMaxLength(100);
            venue.Property(v => v.State).HasColumnName("State").HasMaxLength(2).IsFixedLength();
        });

        builder.ComplexProperty(e => e.Schedule, schedule =>
        {
            schedule.Property(s => s.TimeZoneId).HasColumnName("TimeZoneId").HasMaxLength(64);
            schedule.Property(s => s.StartsAt).HasColumnName("StartsAt");
            schedule.Property(s => s.EndsAt).HasColumnName("EndsAt");
            schedule.Property(s => s.SalesStartAt).HasColumnName("SalesStartAt");
            schedule.Property(s => s.SalesEndAt).HasColumnName("SalesEndAt");
        });

        builder.HasMany(e => e.TicketTypes).WithOne().HasForeignKey("EventId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.TicketTypes).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class TicketTypeConfiguration : IEntityTypeConfiguration<TicketType>
{
    public void Configure(EntityTypeBuilder<TicketType> builder)
    {
        builder.ToTable("TicketTypes", table => table.HasCheckConstraint(
            "CK_TicketTypes_Available_WithinCapacity", "\"Available\" >= 0 AND \"Available\" <= \"Capacity\""));
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.Name).HasMaxLength(100);
        builder.Property(t => t.Price)
            .HasConversion(price => price.Amount, amount => Money.Brl(amount))
            .HasPrecision(10, 2);

        // Written when the Ticket Type is created, then only by conditional UPDATEs (Orders taking and giving back
        // units, the capacity moving by a delta): saving a loaded Event never writes back what it read (ADR 0002).
        builder.Property(t => t.Capacity).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
        builder.Property(t => t.Available).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);
    }
}
