using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Catalog;

public sealed class CatalogHighlightsTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private static readonly DateTimeOffset Now = CatalogArrangement.Now;

    private CatalogArrangement Catalog => new(Api);

    [Fact]
    public async Task Trending_events_are_those_on_sale_with_the_largest_share_sold()
    {
        var half = await Catalog.AddEventAsync("Metade vendida", ticketTypes: [("Pista", 100m, 100)]);
        await Catalog.SetAvailableAsync(half.TicketTypes[0], 50);
        var most = await Catalog.AddEventAsync("Quase esgotado", ticketTypes: [("Pista", 100m, 100)]);
        await Catalog.SetAvailableAsync(most.TicketTypes[0], 4);
        await Catalog.AddEventAsync("Nada vendido", ticketTypes: [("Pista", 100m, 100)]);
        var soldOut = await Catalog.AddEventAsync("Esgotado", ticketTypes: [("Pista", 100m, 100)]);
        await Catalog.SetAvailableAsync(soldOut.TicketTypes[0], 0);
        await Catalog.AddEventAsync("Em breve", salesStartAt: Now.AddDays(2));

        var trending = await GetAsync<IReadOnlyList<EventSummaryBody>>("/api/events/trending");

        trending.Select(e => e.Name).ShouldBe(["Quase esgotado", "Metade vendida", "Nada vendido"]);
    }

    [Fact]
    public async Task Trending_shows_at_most_six_events()
    {
        for (var i = 0; i < 8; i++)
        {
            await Catalog.AddEventAsync($"Evento {i}", startsAt: Now.AddDays(10 + i));
        }

        var trending = await GetAsync<IReadOnlyList<EventSummaryBody>>("/api/events/trending");

        trending.Count.ShouldBe(6);
    }

    [Fact]
    public async Task Cities_are_those_with_upcoming_published_events_in_alphabetical_order()
    {
        await Catalog.AddEventAsync("A", city: "São Paulo");
        await Catalog.AddEventAsync("B", city: "Manaus", state: "AM", timeZone: "America/Manaus");
        await Catalog.AddEventAsync("C", city: "Manaus", state: "AM", timeZone: "America/Manaus");
        await Catalog.AddEventAsync("D", city: "Belém", state: "PA", timeZone: "America/Belem");
        await Catalog.AddEventAsync("E", city: "Recife", state: "PE", startsAt: Now.AddDays(-5));
        await Catalog.AddEventAsync("F", city: "Salvador", state: "BA", published: false);

        var cities = await GetAsync<IReadOnlyList<string>>("/api/events/cities");

        cities.ShouldBe(["Belém", "Manaus", "São Paulo"]);
    }

    private async Task<T> GetAsync<T>(string url) =>
        (await Api.CreateClient().GetFromJsonAsync<T>(
            new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken))!;
}
