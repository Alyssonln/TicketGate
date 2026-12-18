using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Payments;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Payments;

/// <summary>A payment notification taken from the provider; its end-to-end id is the key.</summary>
internal sealed class PixNotificationRecord
{
    public required string EndToEndId { get; init; }
    public required string Txid { get; init; }
    public decimal Amount { get; init; }
    public DateTimeOffset PaidAt { get; init; }
    public DateTimeOffset ReceivedAt { get; init; }

    /// <summary>How the platform first heard of it.</summary>
    public PixSource Source { get; init; }
}

/// <summary>The same Pix heard of again, and ignored: kept so an Order's timeline can show it.</summary>
internal sealed class PixNotificationRepeatRecord
{
    public Guid Id { get; init; }
    public required string EndToEndId { get; init; }
    public required string Txid { get; init; }
    public DateTimeOffset ReceivedAt { get; init; }
    public PixSource Source { get; init; }
}

/// <summary>
/// <c>INSERT … ON CONFLICT DO NOTHING</c> on the end-to-end id: of two transactions taking the same Pix, the second
/// waits for the first and, if it commits, inserts nothing. Neither fails, so neither aborts its transaction. The one
/// that inserted nothing records the repeat instead.
/// </summary>
internal sealed class PixNotificationLog(TicketGateDbContext db) : IPixNotificationLog
{
    public async Task<bool> RecordAsync(
        PixPayment pix, DateTimeOffset receivedAt, PixSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pix);

        var sourceName = source.ToString();
        var inserted = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "PixNotifications" ("EndToEndId", "Txid", "Amount", "PaidAt", "ReceivedAt", "Source")
            VALUES ({pix.EndToEndId}, {pix.Txid}, {pix.Amount}, {pix.PaidAt}, {receivedAt}, {sourceName})
            ON CONFLICT ("EndToEndId") DO NOTHING
            """,
            cancellationToken);
        if (inserted == 1)
        {
            return true;
        }

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "PixNotificationRepeats" ("Id", "EndToEndId", "Txid", "ReceivedAt", "Source")
            VALUES ({Guid.CreateVersion7(receivedAt)}, {pix.EndToEndId}, {pix.Txid}, {receivedAt}, {sourceName})
            """,
            cancellationToken);
        return false;
    }
}
