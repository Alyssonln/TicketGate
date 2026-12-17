using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Respawn;
using Testcontainers.PostgreSql;

namespace TicketGate.FakePixGateway.Tests.Infrastructure;

/// <summary>
/// The gateway in memory against a real PostgreSQL (Testcontainers), shared by the <see cref="UsesGateway"/>
/// collection. The gateway migrates its database at start-up; <see cref="ResetAsync"/> wipes the rows between tests.
/// </summary>
public sealed class GatewayFixture : IAsyncLifetime
{
    // The official image through AWS's public mirror: Docker Hub rate-limits anonymous pulls by IP.
    private readonly PostgreSqlContainer _database =
        new PostgreSqlBuilder("public.ecr.aws/docker/library/postgres:17-alpine").Build();
    private Respawner? _respawner;
    private GatewayFactory? _factory;

    public GatewayFactory Factory => _factory ?? throw new InvalidOperationException("The fixture has not been initialized.");

    public async ValueTask InitializeAsync()
    {
        await _database.StartAsync();
        _factory = new GatewayFactory(_database.GetConnectionString());
        // Boots the host, which applies the migrations.
        _ = _factory.Server;

        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["public"],
            TablesToIgnore = ["__EFMigrationsHistory"],
        });
    }

    public async Task ResetAsync()
    {
        await using var connection = new NpgsqlConnection(_database.GetConnectionString());
        await connection.OpenAsync();
        await _respawner!.ResetAsync(connection);
        Factory.ResetClock();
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

/// <summary>Boots the gateway with a known API key and a clock the tests control.</summary>
public sealed class GatewayFactory(string connectionString) : WebApplicationFactory<Program>
{
    public const string ApiKey = "chave-de-teste-do-gateway";
    public static readonly DateTimeOffset InitialTime = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    public FakeTimeProvider Clock { get; private set; } = new(InitialTime);

    /// <summary>A FakeTimeProvider never goes back in time, so each test gets a new one.</summary>
    public void ResetClock() => Clock = new FakeTimeProvider(InitialTime);

    /// <summary>A client of the platform: it sends the API key.</summary>
    public HttpClient CreatePlatformClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(ApiKeyMiddleware.Header, ApiKey);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:fakepix", connectionString);
        builder.UseSetting("FakePix:ApiKey", ApiKey);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new CurrentClock(this)));
    }

    /// <summary>The gateway's TimeProvider: whatever <see cref="Clock"/> is now.</summary>
    private sealed class CurrentClock(GatewayFactory factory) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => factory.Clock.GetUtcNow();

        public override TimeZoneInfo LocalTimeZone => factory.Clock.LocalTimeZone;

        public override long TimestampFrequency => factory.Clock.TimestampFrequency;

        public override long GetTimestamp() => factory.Clock.GetTimestamp();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            factory.Clock.CreateTimer(callback, state, dueTime, period);
    }
}

[CollectionDefinition(nameof(UsesGateway))]
public sealed class UsesGateway : ICollectionFixture<GatewayFixture>;

/// <summary>Base class for contract tests: each starts from empty tables and the initial time.</summary>
[Collection(nameof(UsesGateway))]
public abstract class GatewayTest(GatewayFixture fixture) : IAsyncLifetime
{
    protected GatewayFactory Gateway => fixture.Factory;

    public async ValueTask InitializeAsync() => await fixture.ResetAsync();

    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }
}
