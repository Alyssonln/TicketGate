using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Infrastructure.Persistence;
using TicketGate.Infrastructure.Persistence.Seed;

namespace TicketGate.Api.IntegrationTests.Catalog;

public sealed class CatalogSeedTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    [Fact]
    public async Task The_development_seed_fills_the_catalog_with_every_sales_status_once()
    {
        await SeedAsync();
        await SeedAsync();

        var events = (await Api.CreateClient().GetFromJsonAsync<IReadOnlyList<EventSummaryBody>>(
            new Uri("/api/events", UriKind.Relative), TestContext.Current.CancellationToken))!;

        events.Count.ShouldBe(9);
        events.Select(e => e.SalesStatus).Distinct().Order().ShouldBe(["Closed", "NotYetOpen", "Open", "SoldOut"]);
        events.ShouldContain(e => e.StartsAt <= TicketGateApiFactory.InitialTime && e.SalesStatus == "Open");
        events.ShouldContain(e => e.AvailableTickets > 0 && e.AvailableTickets <= 5);
    }

    [Fact]
    public async Task Every_seeded_event_has_a_cover_that_is_served()
    {
        await SeedAsync();
        var client = Api.CreateClient();

        var events = (await client.GetFromJsonAsync<IReadOnlyList<EventSummaryBody>>(
            new Uri("/api/events", UriKind.Relative), TestContext.Current.CancellationToken))!;

        foreach (var @event in events)
        {
            var cover = await client.GetAsync(
                new Uri($"/api/images/{@event.CoverImageId}", UriKind.Relative), TestContext.Current.CancellationToken);
            cover.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, @event.Name);
            cover.Content.Headers.ContentType?.MediaType.ShouldBe("image/png");
        }
    }

    private async Task SeedAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        await CatalogSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<TicketGateDbContext>(), Api.Clock, TestContext.Current.CancellationToken);
    }
}
