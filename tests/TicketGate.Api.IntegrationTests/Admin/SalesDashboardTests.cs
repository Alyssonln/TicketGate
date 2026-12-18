using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Api.IntegrationTests.Payments;

namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>
/// The Administrator's dashboard of one Event: sold, reserved now, available, revenue, and sales by day at the venue.
/// </summary>
public sealed class SalesDashboardTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);

    [Fact]
    public async Task Sold_reserved_available_and_revenue_per_ticket_type_and_in_total()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100), ("VIP", 400m, 10)]);
        var pista = @event.TicketTypes.Single(t => t.Name == "Pista");
        var vip = @event.TicketTypes.Single(t => t.Name == "VIP");

        // Wednesday 16/12, 09:00 in São Paulo: two Pista, paid.
        await Pix.PayAsync(await (await BuyerSession.SignUpAsync(Api, "ana@example.com")).PlacedAsync(@event, 2));

        // The next day: one VIP, paid; a Reservation that ran out; three Pista reserved now.
        Api.Clock.Advance(TimeSpan.FromDays(1));
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        var vipOrder = await bruno.PlaceAsync(new PlaceOrderBody(@event.Id, [new PlaceOrderItemBody(vip.Id, 1)]));
        await Pix.PayAsync(await BuyerSession.ReadAsync(vipOrder));
        await (await BuyerSession.SignUpAsync(Api, "carla@example.com")).PlacedAsync(@event, 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(18));
        await (await BuyerSession.SignUpAsync(Api, "davi@example.com")).PlacedAsync(@event, 3);

        var sales = await SalesAsync(await new AdminArrangement(Api).SignInAsAdminAsync(), @event.Id);

        sales.EventName.ShouldBe("Festival Aurora");
        sales.TicketTypes.ShouldBe(
        [
            new TicketTypeSalesBody(pista.Id, "Pista", 180m, 100, Sold: 2, Reserved: 3, Available: 95, Revenue: 360m),
            new TicketTypeSalesBody(vip.Id, "VIP", 400m, 10, Sold: 1, Reserved: 0, Available: 9, Revenue: 400m),
        ]);
        (sales.Sold, sales.Reserved, sales.Available, sales.Revenue).ShouldBe((3, 3, 104, 760m));
        sales.Daily.ShouldBe(
        [
            new DailySalesBody(new DateOnly(2026, 12, 16), 2, 360m),
            new DailySalesBody(new DateOnly(2026, 12, 17), 1, 400m),
        ]);
    }

    [Fact]
    public async Task Days_without_sales_between_the_first_and_the_last_show_as_zero_and_days_follow_the_venue()
    {
        // 16/12 at 12:00 UTC is still the 16th in Manaus (08:00); 18/12 at 03:30 UTC is 23:30 on the 17th there.
        var @event = await Catalog.AddEventAsync(timeZone: "America/Manaus");
        await Pix.PayAsync(await (await BuyerSession.SignUpAsync(Api, "ana@example.com")).PlacedAsync(@event, 1));
        Api.Clock.Advance(TimeSpan.FromHours(39.5));
        await Pix.PayAsync(await (await BuyerSession.SignUpAsync(Api, "bruno@example.com")).PlacedAsync(@event, 2));

        var sales = await SalesAsync(await new AdminArrangement(Api).SignInAsAdminAsync(), @event.Id);

        sales.Daily.ShouldBe(
        [
            new DailySalesBody(new DateOnly(2026, 12, 16), 1, 180m),
            new DailySalesBody(new DateOnly(2026, 12, 17), 2, 360m),
        ]);
    }

    [Fact]
    public async Task An_event_without_orders_has_everything_available_and_no_sales_days()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);

        var sales = await SalesAsync(await new AdminArrangement(Api).SignInAsAdminAsync(), @event.Id);

        (sales.Sold, sales.Reserved, sales.Available, sales.Revenue).ShouldBe((0, 0, 100, 0m));
        sales.Daily.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_event_is_not_found()
    {
        var admin = await new AdminArrangement(Api).SignInAsAdminAsync();

        (await admin.GetAsync($"/api/admin/events/{Guid.CreateVersion7()}/sales")).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
    }

    internal static async Task<EventSalesBody> SalesAsync(Browser admin, Guid eventId)
    {
        var response = await admin.GetAsync($"/api/admin/events/{eventId}/sales");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<EventSalesBody>(TestContext.Current.CancellationToken))!;
    }
}
