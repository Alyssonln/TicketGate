using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TicketGate.Application.Emails;
using TicketGate.Infrastructure.Emails;

namespace TicketGate.Infrastructure.Persistence.Configurations;

internal sealed class OutgoingEmailConfiguration : IEntityTypeConfiguration<OutgoingEmail>
{
    /// <summary>One message per fact: the transition that records it wins once (ADR 0002), and this says so too.</summary>
    public const string OnePerFact = "IX_OutboxEmails_Kind_SubjectId";

    public void Configure(EntityTypeBuilder<OutgoingEmail> builder)
    {
        builder.ToTable("OutboxEmails");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.To).HasMaxLength(256);
        builder.Property(e => e.Subject).HasMaxLength(200);
        builder.Property(e => e.LastError).HasMaxLength(EmailOutbox.MaxErrorLength);

        builder.HasIndex(e => new { e.Kind, e.SubjectId }).IsUnique().HasDatabaseName(OnePerFact);
        builder.HasIndex(e => new { e.RecipientId, e.CreatedAt });
        // The delivery looks for what is still to be sent and due.
        builder.HasIndex(e => e.NextAttemptAt).HasFilter("\"SentAt\" IS NULL AND \"NextAttemptAt\" IS NOT NULL");
    }
}
