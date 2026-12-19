using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TicketGate.Infrastructure.Identity;
using TicketGate.Infrastructure.Persistence;
using TicketGate.Infrastructure.Persistence.Seed;

namespace TicketGate.MigrationService;

/// <summary>
/// Applies pending EF Core migrations (and, with <c>Seed:Demo</c>, the sample data; with <c>Seed:Reset</c> too, after
/// wiping every row: the demo's daily reset), then stops the process.
/// Aspire starts the API only after this completes; in production it runs as a Container Apps Job before each revision (ADR 0004).
/// </summary>
internal sealed partial class MigrationWorker(
    IServiceProvider services,
    IConfiguration configuration,
    TimeProvider clock,
    IHostApplicationLifetime lifetime,
    ILogger<MigrationWorker> logger) : BackgroundService
{
    public const string ActivitySourceName = "TicketGate.Migrations";

    /// <summary>Turns on the sample data (development and the public demo).</summary>
    public const string SeedDemoKey = "Seed:Demo";

    /// <summary>
    /// The demo's daily reset (a scheduled Job at 04:00 in Brasília): wipes every row first, then seeds as on a new
    /// database. Only together with <see cref="SeedDemoKey"/>, so a misconfigured production run never wipes real data.
    /// </summary>
    public const string SeedResetKey = "Seed:Reset";

    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var activity = ActivitySource.StartActivity("Migrating database", ActivityKind.Client);

        try
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<TicketGateDbContext>();

            await db.Database.CreateExecutionStrategy()
                .ExecuteAsync(() => db.Database.MigrateAsync(stoppingToken));

            LogMigrated(logger);

            if (configuration.GetValue<bool>(SeedResetKey))
            {
                if (!configuration.GetValue<bool>(SeedDemoKey))
                {
                    throw new InvalidOperationException($"{SeedResetKey} wipes the database: it runs only with {SeedDemoKey}.");
                }

                await DemoReset.WipeAsync(db, stoppingToken);
                LogWiped(logger);
            }

            // The only way an Admin comes to exist.
            if (configuration["Seed:Admin:Email"] is { Length: > 0 } adminEmail
                && configuration["Seed:Admin:Password"] is { Length: > 0 } adminPassword)
            {
                await AccountSeeder.SeedAdminAsync(
                    scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
                    clock,
                    configuration["Seed:Admin:Name"] ?? "Administrador",
                    adminEmail,
                    adminPassword,
                    stoppingToken);
                LogAdminSeeded(logger, adminEmail);
            }

            if (configuration.GetValue<bool>(SeedDemoKey))
            {
                await DemoSeeder.SeedAsync(scope.ServiceProvider, clock, stoppingToken);
                LogSeeded(logger);
            }
        }
        catch (Exception exception)
        {
            activity?.AddException(exception);
            LogMigrationFailed(logger, exception);
            Environment.ExitCode = 1;
            throw;
        }
        finally
        {
            lifetime.StopApplication();
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Database migrations applied")]
    private static partial void LogMigrated(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Admin {Email} seeded (kept if it already existed)")]
    private static partial void LogAdminSeeded(ILogger logger, string email);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo data seeded: catalog and fictitious Buyers (skipped if Events already existed)")]
    private static partial void LogSeeded(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Demo reset: every row deleted; seeding again")]
    private static partial void LogWiped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Applying database migrations failed")]
    private static partial void LogMigrationFailed(ILogger logger, Exception exception);
}
