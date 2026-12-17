using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Domain.Events;

namespace TicketGate.Api.IntegrationTests.Catalog;

public sealed class CatalogListTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private static readonly DateTimeOffset Now = CatalogArrangement.Now;

    private CatalogArrangement Catalog => new(Api);

    [Fact]
    public async Task Lists_published_events_that_have_not_ended_soonest_first()
    {
        await Catalog.AddEventAsync("Depois", startsAt: Now.AddDays(20));
        await Catalog.AddEventAsync("Antes", startsAt: Now.AddDays(10));
        await Catalog.AddEventAsync("Acontecendo agora", startsAt: Now.AddHours(-1), duration: TimeSpan.FromHours(3));
        await Catalog.AddEventAsync("Já passou", startsAt: Now.AddDays(-2));
        await Catalog.AddEventAsync("Rascunho", startsAt: Now.AddDays(5), published: false);

        var events = await ListAsync("/api/events");

        events.Select(e => e.Name).ShouldBe(["Acontecendo agora", "Antes", "Depois"]);
    }

    [Fact]
    public async Task Each_event_carries_what_the_list_shows()
    {
        var startsAt = new DateTimeOffset(2027, 4, 10, 0, 0, 0, TimeSpan.Zero);
        var salesStartAt = Now.AddDays(5);
        var @event = await Catalog.AddEventAsync(
            "Noite de Jazz",
            category: EventCategory.Shows,
            venue: "Teatro Amazonas",
            city: "Manaus",
            state: "AM",
            timeZone: "America/Manaus",
            startsAt: startsAt,
            duration: TimeSpan.FromHours(3),
            salesStartAt: salesStartAt,
            ticketTypes: [("Camarote", 250m, 6), ("Plateia", 120m, 15)]);

        var events = await ListAsync("/api/events");

        events.ShouldBe([
            new EventSummaryBody(
                @event.Id,
                "Noite de Jazz",
                "Shows",
                "Teatro Amazonas",
                "Manaus",
                "AM",
                "America/Manaus",
                startsAt,
                startsAt.AddHours(3),
                salesStartAt,
                "NotYetOpen",
                120m,
                21,
                @event.CoverImageId),
        ]);
    }

    [Fact]
    public async Task The_lowest_price_only_counts_ticket_types_still_for_sale()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Plateia", 120m, 150), ("Camarote", 250m, 30)]);
        await Catalog.SetAvailableAsync(@event.TicketTypes[0], 0);

        var events = await ListAsync("/api/events");

        events.Single().LowestPrice.ShouldBe(250m);
    }

    [Fact]
    public async Task The_sales_status_follows_the_sales_window_and_the_stock()
    {
        await Catalog.AddEventAsync("Em breve", salesStartAt: Now.AddDays(1));
        await Catalog.AddEventAsync("À venda", startsAt: Now.AddDays(31));
        await Catalog.AddEventAsync(
            "Encerradas", startsAt: Now.AddDays(32), salesEndAt: Now.AddHours(-1));
        var soldOut = await Catalog.AddEventAsync("Esgotado", startsAt: Now.AddDays(33));
        await Catalog.SetAvailableAsync(soldOut.TicketTypes[0], 0);

        var events = await ListAsync("/api/events");

        events.ToDictionary(e => e.Name, e => e.SalesStatus).ShouldBe(new Dictionary<string, string>
        {
            ["Em breve"] = "NotYetOpen",
            ["À venda"] = "Open",
            ["Encerradas"] = "Closed",
            ["Esgotado"] = "SoldOut",
        });
    }

    [Theory]
    [InlineData("aurora")]
    [InlineData("AURORA")]
    [InlineData("ana vitória")]
    [InlineData("Ana Vitoria")]
    [InlineData("sao paulo")]
    [InlineData("pacaembu")]
    public async Task Search_matches_name_artist_city_or_venue_ignoring_case_and_accents(string search)
    {
        await Catalog.AddEventAsync(
            "Festival Aurora", description: "Com Ana Vitória e banda.", venue: "Arena Pacaembu", city: "São Paulo");
        await Catalog.AddEventAsync(
            "Noite de Jazz", venue: "Teatro Amazonas", city: "Manaus", state: "AM", timeZone: "America/Manaus");

        var events = await ListAsync($"/api/events?search={Uri.EscapeDataString(search)}");

        events.Select(e => e.Name).ShouldBe(["Festival Aurora"]);
    }

    [Fact]
    public async Task Search_treats_wildcards_literally()
    {
        await Catalog.AddEventAsync("Festival Aurora");

        var events = await ListAsync("/api/events?search=%25");

        events.ShouldBeEmpty();
    }

    [Fact]
    public async Task Filters_by_category()
    {
        await Catalog.AddEventAsync("Clássico do Nordeste", category: EventCategory.Sports);
        await Catalog.AddEventAsync("Riso Solto", category: EventCategory.TheaterAndComedy);

        var events = await ListAsync("/api/events?category=TheaterAndComedy");

        events.Select(e => e.Name).ShouldBe(["Riso Solto"]);
    }

    [Fact]
    public async Task Filters_by_city()
    {
        await Catalog.AddEventAsync("Em Recife", city: "Recife", state: "PE", timeZone: "America/Recife");
        await Catalog.AddEventAsync("Em Manaus", city: "Manaus", state: "AM", timeZone: "America/Manaus");

        var events = await ListAsync("/api/events?city=Recife");

        events.Select(e => e.Name).ShouldBe(["Em Recife"]);
    }

    [Fact]
    public async Task Filters_by_dates_at_the_venue()
    {
        // 01:30 UTC on Jan 21 is still 21:30 of Jan 20 in Manaus (UTC-4).
        await Catalog.AddEventAsync(
            "Noite do dia 20 em Manaus",
            city: "Manaus",
            state: "AM",
            timeZone: "America/Manaus",
            startsAt: new DateTimeOffset(2027, 1, 21, 1, 30, 0, TimeSpan.Zero));
        await Catalog.AddEventAsync("Dia 21 em São Paulo", startsAt: new DateTimeOffset(2027, 1, 21, 15, 0, 0, TimeSpan.Zero));
        await Catalog.AddEventAsync("Dia 23 em São Paulo", startsAt: new DateTimeOffset(2027, 1, 23, 15, 0, 0, TimeSpan.Zero));

        var onThe20th = await ListAsync("/api/events?from=2027-01-20&to=2027-01-20");
        var from21To23 = await ListAsync("/api/events?from=2027-01-21&to=2027-01-23");

        onThe20th.Select(e => e.Name).ShouldBe(["Noite do dia 20 em Manaus"]);
        from21To23.Select(e => e.Name).ShouldBe(["Dia 21 em São Paulo", "Dia 23 em São Paulo"]);
    }

    private async Task<IReadOnlyList<EventSummaryBody>> ListAsync(string url) =>
        (await Api.CreateClient().GetFromJsonAsync<IReadOnlyList<EventSummaryBody>>(
            new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken))!;
}
