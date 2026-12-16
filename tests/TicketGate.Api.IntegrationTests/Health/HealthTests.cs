using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Health;

public sealed class HealthTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    [Fact]
    public async Task Health_reports_healthy_when_the_database_is_reachable()
    {
        var response = await Api.CreateClient().GetAsync(
            new Uri("/api/health", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<HealthBody>(TestContext.Current.CancellationToken);
        body.ShouldBe(new HealthBody("Healthy", "Healthy", TicketGateApiFactory.InitialTime));
    }
}
