using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Admin;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Tickets;

namespace TicketGate.Api.IntegrationTests.Demo;

/// <summary>
/// The demo's seed: a realistic catalog dated relative to today, whose sales are real Orders of about fifty fictitious
/// Buyers (some of them waiting for a cancellation decision), applied once however often it runs.
/// </summary>
public sealed class DemoSeedTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private DemoArrangement Demo => new(Api);

    [Fact]
    public async Task Seeding_twice_gives_twelve_events_in_every_state_once()
    {
        var admin = await new AdminArrangement(Api).SignInAsAdminAsync();
        await Demo.SeedAsync();
        await Demo.SeedAsync();

        var all = await GetAsync<IReadOnlyList<AdminEventListItemBody>>(admin, "/api/admin/events");
        all.Count.ShouldBe(12);
        all.ShouldAllBe(e => e.Status == "Published");
        all.Count(e => e.StartsAt < Api.Clock.GetUtcNow().AddDays(-1)).ShouldBe(2);

        var listed = await GetAsync<IReadOnlyList<EventSummaryBody>>(admin, "/api/events");
        listed.Count.ShouldBe(10);
        listed.Select(e => e.SalesStatus).Distinct().Order().ShouldBe(["Closed", "NotYetOpen", "Open", "SoldOut"]);
        listed.ShouldContain(e => e.StartsAt <= Api.Clock.GetUtcNow() && e.SalesStatus == "Open");
        listed.ShouldContain(e => e.AvailableTickets > 0 && e.AvailableTickets <= 5);
        listed.Select(e => e.Category).Distinct().Count().ShouldBe(3);
        listed.Select(e => e.TimeZone).Distinct().Count().ShouldBeGreaterThanOrEqualTo(5);
    }

    [Fact]
    public async Task Every_ticket_the_catalog_shows_as_sold_was_bought_by_a_fictitious_buyer()
    {
        var admin = await new AdminArrangement(Api).SignInAsAdminAsync();
        await Demo.SeedAsync();

        var buyers = new HashSet<string>();
        var sold = 0;
        foreach (var @event in await GetAsync<IReadOnlyList<AdminEventListItemBody>>(admin, "/api/admin/events"))
        {
            var sales = await GetAsync<EventSalesBody>(admin, $"/api/admin/events/{@event.Id}/sales");
            sales.TicketTypes.ShouldAllBe(t => t.Sold + t.Reserved + t.Available == t.Capacity, @event.Name);
            sold += sales.Sold;

            var orders = await GetAsync<IReadOnlyList<AdminOrderListItemBody>>(admin, $"/api/admin/orders?eventId={@event.Id}");
            buyers.UnionWith(orders.Select(o => o.BuyerEmail));
        }

        sold.ShouldBeGreaterThan(1000);
        buyers.Count.ShouldBeInRange(40, 50);
    }

    [Fact]
    public async Task Some_fictitious_buyers_wait_for_a_cancellation_decision()
    {
        var admin = await new AdminArrangement(Api).SignInAsAdminAsync();
        await Demo.SeedAsync();

        var queue = await CancellationArrangement.QueueAsync(admin);

        queue.Count.ShouldBeInRange(3, 10);
        queue.ShouldAllBe(r => r.EventStartsAt > Api.Clock.GetUtcNow());
    }

    [Fact]
    public async Task Every_seeded_event_has_its_own_photo_as_cover()
    {
        var admin = await new AdminArrangement(Api).SignInAsAdminAsync();
        await Demo.SeedAsync();

        var covers = new HashSet<long>();
        foreach (var @event in await GetAsync<IReadOnlyList<EventSummaryBody>>(admin, "/api/events"))
        {
            var cover = await admin.GetAsync($"/api/images/{@event.CoverImageId}");
            cover.StatusCode.ShouldBe(HttpStatusCode.OK, @event.Name);
            cover.Content.Headers.ContentType?.MediaType.ShouldBe("image/jpeg", @event.Name);
            covers.Add((await cover.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).LongLength);
        }

        covers.Count.ShouldBe(10);
    }

    /// <summary>The demo's two-minute script buys into it and checks the Ticket in, at whatever time of the day.</summary>
    [Fact]
    public async Task The_event_happening_now_is_still_on_sale_when_the_next_daily_reset_comes()
    {
        var visitor = new Browser(Api.CreateClient());
        await Demo.SeedAsync();

        Api.Clock.Advance(TimeSpan.FromHours(24.5));

        var listed = await GetAsync<IReadOnlyList<EventSummaryBody>>(visitor, "/api/events");
        listed.ShouldContain(e => e.StartsAt <= Api.Clock.GetUtcNow() && e.SalesStatus == "Open");
    }

    private static async Task<T> GetAsync<T>(Browser browser, string path)
    {
        var response = await browser.GetAsync(path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, path);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }
}

public sealed record AdminEventListItemBody(
    Guid Id, string Name, string Category, string Status, string City, string State, string TimeZone, DateTimeOffset StartsAt);
