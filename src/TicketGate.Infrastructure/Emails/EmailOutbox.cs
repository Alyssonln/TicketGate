using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Emails;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Emails;

/// <summary>The outbox as a table of the platform's database, written with the facts it tells of.</summary>
internal sealed class EmailOutbox(TicketGateDbContext db) : IEmailOutbox
{
    public const int MaxErrorLength = 1000;

    public void Enqueue(OutgoingEmail email) => db.OutgoingEmails.Add(email);

    public async Task<IReadOnlyList<OutgoingEmail>> ListForRecipientAsync(Guid recipientId, CancellationToken cancellationToken) =>
        await db.OutgoingEmails.AsNoTracking()
            .Where(e => e.RecipientId == recipientId)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<OutgoingEmail>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        await db.OutgoingEmails.AsNoTracking()
            .Where(e => e.SentAt == null && e.NextAttemptAt != null && e.NextAttemptAt <= now)
            .OrderBy(e => e.NextAttemptAt)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<int?> ClaimAsync(
        Guid emailId, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        // One statement claims it and reads its count as of the claim (not as listed, which may be stale). Not composed
        // any further, so EF sends it as written (an UPDATE cannot be a subquery).
        var claimed = await db.Database.SqlQuery<int>(
                $"""
                 UPDATE "OutboxEmails" SET "NextAttemptAt" = {leaseUntil}
                 WHERE "Id" = {emailId} AND "SentAt" IS NULL AND "NextAttemptAt" IS NOT NULL AND "NextAttemptAt" <= {now}
                 RETURNING "FailedAttempts" AS "Value"
                 """)
            .ToListAsync(cancellationToken);
        return claimed.Count == 1 ? claimed[0] : null;
    }

    public Task MarkSentAsync(Guid emailId, DateTimeOffset sentAt, CancellationToken cancellationToken) =>
        db.OutgoingEmails
            .Where(e => e.Id == emailId)
            .ExecuteUpdateAsync(
                update => update.SetProperty(e => e.SentAt, sentAt).SetProperty(e => e.NextAttemptAt, (DateTimeOffset?)null),
                cancellationToken);

    public Task MarkFailedAsync(
        Guid emailId,
        DateTimeOffset claimedUntil,
        string failure,
        DateTimeOffset? nextAttemptAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(failure);

        var kept = failure.Length > MaxErrorLength ? failure[..MaxErrorLength] : failure;
        return db.OutgoingEmails
            .Where(e => e.Id == emailId && e.SentAt == null && e.NextAttemptAt == claimedUntil)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(e => e.FailedAttempts, e => e.FailedAttempts + 1)
                    .SetProperty(e => e.LastError, kept)
                    .SetProperty(e => e.NextAttemptAt, nextAttemptAt),
                cancellationToken);
    }
}
