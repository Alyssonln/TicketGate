using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.MigrationService;

/// <summary>
/// Applies pending EF Core migrations, then stops the process. Aspire starts the API only after this
/// completes; in production it runs as a Container Apps Job before each revision (ADR 0004).
/// </summary>
internal sealed partial class MigrationWorker(
    IServiceProvider services,
    IHostApplicationLifetime lifetime,
    ILogger<MigrationWorker> logger) : BackgroundService
{
    public const string ActivitySourceName = "TicketGate.Migrations";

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

    [LoggerMessage(Level = LogLevel.Error, Message = "Applying database migrations failed")]
    private static partial void LogMigrationFailed(ILogger logger, Exception exception);
}
