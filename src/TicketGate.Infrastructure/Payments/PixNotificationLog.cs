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
}

/// <summary>
/// <c>INSERT … ON CONFLICT DO NOTHING</c> on the end-to-end id: of two transactions taking the same Pix, the second
/// waits for the first and, if it commits, inserts nothing. Neither fails, so neither aborts its transaction.
/// </summary>
internal sealed class PixNotificationLog(TicketGateDbContext db) : IPixNotificationLog
{
    public async Task<bool> RecordAsync(PixPayment pix, DateTimeOffset receivedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pix);

        var inserted = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "PixNotifications" ("EndToEndId", "Txid", "Amount", "PaidAt", "ReceivedAt")
            VALUES ({pix.EndToEndId}, {pix.Txid}, {pix.Amount}, {pix.PaidAt}, {receivedAt})
            ON CONFLICT ("EndToEndId") DO NOTHING
            """,
            cancellationToken);
        return inserted == 1;
    }
}
