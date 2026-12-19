using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;

namespace TicketGate.EndToEndTests.Infrastructure;

/// <summary>
/// The real AppHost (platform, its migrations and seed, the SPA, Fake Pix Gateway, PostgreSQL), started once for the
/// <see cref="UsesApp"/> collection. Only what a test run needs differs from development: a throwaway database, and
/// Charges that expire within seconds instead of minutes.
/// </summary>
public sealed class TicketGateApp : IAsyncLifetime
{
    /// <summary>
    /// How long a Charge can be paid for here: short enough for a test to wait for one to expire, long enough for a
    /// browser on a busy CI runner to pay one.
    /// </summary>
    public static readonly TimeSpan ChargeLifetime = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(5);

    private DistributedApplication? _app;

    private DistributedApplication App => _app ?? throw new InvalidOperationException("The app has not started.");

    public async ValueTask InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(StartTimeout);
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.TicketGate_AppHost>(timeout.Token);

        // A database that lives and dies with the run: not the persistent development one, nor its volume. The
        // image comes through AWS's public mirror: Docker Hub rate-limits anonymous pulls by IP.
        var postgres = builder.CreateResourceBuilder<PostgresServerResource>("postgres")
            .WithLifetime(ContainerLifetime.Session)
            .WithImageRegistry("public.ecr.aws")
            .WithImage("docker/library/postgres", "17-alpine");
        foreach (var volume in postgres.Resource.Annotations.OfType<ContainerMountAnnotation>().ToList())
        {
            postgres.Resource.Annotations.Remove(volume);
        }

        builder.CreateResourceBuilder<Aspire.Hosting.Dotnet.DotnetProjectResource>("api")
            .WithEnvironment("Orders__ChargeLifetime", ChargeLifetime.ToString("c"))
            .WithEnvironment("Orders__ReservationMargin", TimeSpan.Zero.ToString("c"));

        _app = await builder.BuildAsync(timeout.Token);
        await _app.StartAsync(timeout.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("fakepix-gateway", timeout.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("api", timeout.Token);
        await _app.ResourceNotifications.WaitForResourceHealthyAsync("web", timeout.Token);
    }

    /// <summary>Where the SPA is served (Vite, which forwards /api: one origin, as in production).</summary>
    public Uri Spa => App.GetEndpoint("web", "http");

    /// <summary>A browser on the platform, as it arrives through the hosting ingress (TLS ended there).</summary>
    public PlatformBrowser Browser() => new(new HttpClient(new IngressHandler(new HttpClientHandler { UseCookies = false }))
    {
        BaseAddress = App.GetEndpoint("api", "http"),
    });

    /// <summary>The Fake Bank: whoever pays a Charge.</summary>
    public FakeBank FakeBank() => new(new HttpClient { BaseAddress = App.GetEndpoint("fakepix-gateway", "http") });

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}

[CollectionDefinition(nameof(UsesApp))]
public sealed class UsesApp : ICollectionFixture<TicketGateApp>;
