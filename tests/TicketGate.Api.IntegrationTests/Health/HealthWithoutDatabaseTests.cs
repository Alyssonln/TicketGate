using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Health;

public sealed class HealthWithoutDatabaseTests : IAsyncLifetime
{
    private readonly TicketGateApiFactory _api = new(UnreachableDatabase.ConnectionString);

    [Fact]
    public async Task Health_reports_unhealthy_with_503_when_the_database_is_unreachable()
    {
        var response = await _api.CreateClient().GetAsync(
            new Uri("/api/health", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var body = await response.Content.ReadFromJsonAsync<HealthBody>(TestContext.Current.CancellationToken);
        body.ShouldBe(new HealthBody("Unhealthy", "Unhealthy", TicketGateApiFactory.InitialTime));
    }

    [Fact]
    public async Task Health_answers_promptly_instead_of_retrying_an_unreachable_database()
    {
        var client = _api.CreateClient();
        var stopwatch = Stopwatch.StartNew();

        await client.GetAsync(new Uri("/api/health", UriKind.Relative), TestContext.Current.CancellationToken);

        // Probes (Aspire, Container Apps) give up after a few seconds; a health check must not outlast them.
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _api.DisposeAsync();
}
