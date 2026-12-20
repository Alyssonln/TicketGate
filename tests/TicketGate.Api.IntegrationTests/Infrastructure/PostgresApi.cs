using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Respawn;
using Testcontainers.PostgreSql;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Api.IntegrationTests.Infrastructure;

/// <summary>
/// One real PostgreSQL (Testcontainers) and one in-memory API shared by every test in
/// the <see cref="UsesPostgresApi"/> collection. Migrations run once; <see cref="ResetAsync"/> wipes data between tests.
/// </summary>
public sealed class PostgresApi : IAsyncLifetime
{
    // The official image through AWS's public mirror: Docker Hub rate-limits anonymous pulls by IP,
    // and CI runners share IPs.
    private readonly PostgreSqlContainer _database =
        new PostgreSqlBuilder("public.ecr.aws/docker/library/postgres:17-alpine").Build();
    private Respawner? _respawner;
    private TicketGateApiFactory? _factory;

    public TicketGateApiFactory Factory =>
        _factory ?? throw new InvalidOperationException("The fixture has not been initialized.");

    public async ValueTask InitializeAsync()
    {
        await _database.StartAsync();
        // Many tests sign in from the same (unknown) address: the account rate limit is tested on its own.
        // The container accepts 100 connections; the concurrency suite fires hundreds of requests at once,
        // which wait (up to a minute) for one of these instead of being refused.
        _factory = new TicketGateApiFactory(
            _database.GetConnectionString() + ";Maximum Pool Size=40;Timeout=60",
            new Dictionary<string, string?> { ["RateLimiting:Account:PermitLimit"] = "100000" });

        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TicketGateDbContext>().Database.MigrateAsync();
    }

    /// <summary>The database itself, for a second process on it (another API instance, a Job).</summary>
    public string ConnectionString => _database.GetConnectionString();

    /// <summary>Deletes every row (keeping the schema) and puts the clock back to its start.</summary>
    public async Task ResetAsync()
    {
        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();

        _respawner ??= await CreateRespawnerAsync(connection);
        if (_respawner is not null)
        {
            await _respawner.ResetAsync(connection);
        }

        Factory.ResetClock();
        Factory.PixGateway.Reset();
        Factory.EmailSender.Reset();
        Factory.EmailTemplatesFail = false;
        Factory.DemoMode = false;
    }

    /// <summary>Returns null while the schema has no tables yet: Respawn refuses to run on an empty schema.</summary>
    private static async Task<Respawner?> CreateRespawnerAsync(NpgsqlConnection connection)
    {
        await using var countTables = new NpgsqlCommand(
            """
            SELECT count(*) FROM information_schema.tables
            WHERE table_schema = 'public' AND table_type = 'BASE TABLE' AND table_name <> '__EFMigrationsHistory'
            """,
            connection);
        if ((long)(await countTables.ExecuteScalarAsync())! == 0)
        {
            return null;
        }

        return await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["public"],
            // Roles are reference data inserted by a migration, like the schema itself.
            TablesToIgnore = ["__EFMigrationsHistory", "AspNetRoles"],
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        await _database.DisposeAsync();
    }
}

[CollectionDefinition(nameof(UsesPostgresApi))]
public sealed class UsesPostgresApi : ICollectionFixture<PostgresApi>;

/// <summary>Base class for tests that need the real database: starts each test from empty tables.</summary>
[Collection(nameof(UsesPostgresApi))]
public abstract class PostgresApiTest(PostgresApi fixture) : IAsyncLifetime
{
    protected TicketGateApiFactory Api => fixture.Factory;

    protected string ConnectionString => fixture.ConnectionString;

    public async ValueTask InitializeAsync() => await fixture.ResetAsync();

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
