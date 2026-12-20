using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace TicketGate.Infrastructure.Persistence.Seed;

/// <summary>
/// The demo's daily reset (<c>Seed:Reset</c>, 04:00 in Brasília): every row of every table the platform maps is
/// deleted (Visitantes, their Orders and e-mails included), keeping only the schema and the roles a migration
/// inserted. The migration service then seeds the Administrator and the demo again, as on a new database.
/// </summary>
public static class DemoReset
{
    /// <summary>
    /// Not the demo's data: the roles come with the schema (a migration's HasData), and the session keys belong to the
    /// API, which may be running and holds them in memory.
    /// </summary>
    private static readonly string[] Kept = ["AspNetRoles", "DataProtectionKeys"];

    public static async Task WipeAsync(TicketGateDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        var tables = db.Model.GetEntityTypes()
            .Where(t => t.GetTableName() is not null && !t.IsOwned())
            .Select(t => (Schema: t.GetSchema() ?? "public", Table: t.GetTableName()!))
            .Where(t => !Kept.Contains(t.Table))
            .Distinct()
            .Select(t => $"\"{t.Schema}\".\"{t.Table}\"")
            .ToList();

        // Names come from the model, not from anyone's input.
#pragma warning disable EF1002
        await db.Database.ExecuteSqlRawAsync(
            $"TRUNCATE {string.Join(", ", tables)} RESTART IDENTITY CASCADE", cancellationToken);
#pragma warning restore EF1002
    }
}
