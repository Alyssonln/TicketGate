using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Api.IntegrationTests.Payments;

namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>The Administrator finds any Order: newest first, narrowed by Event, status and code.</summary>
public sealed class AdminOrderListTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);

    [Fact]
    public async Task Every_order_newest_first_with_its_event_and_buyer()
    {
        var aurora = await Catalog.AddEventAsync("Festival Aurora", ticketTypes: [("Pista", 180m, 100)]);
        var paid = await (await BuyerSession.SignUpAsync(Api, "ana@example.com")).PlacedAsync(aurora, 2);
        await Pix.PayAsync(paid);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        var pending = await (await BuyerSession.SignUpAsync(Api, "bruno@example.com")).PlacedAsync(aurora, 1);

        var orders = await ListAsync(await AdminAsync(), "");

        orders.ShouldBe(
        [
            new AdminOrderListItemBody(
                pending.Id, pending.Code, "AwaitingPayment", aurora.Id, "Festival Aurora", "Ana Souza",
                "bruno@example.com", 1, 180m, Api.Clock.GetUtcNow()),
            new AdminOrderListItemBody(
                paid.Id, paid.Code, "Paid", aurora.Id, "Festival Aurora", "Ana Souza",
                "ana@example.com", 2, 360m, Api.Clock.GetUtcNow().AddMinutes(-1)),
        ]);
    }

    [Fact]
    public async Task Narrowed_by_event()
    {
        var aurora = await Catalog.AddEventAsync("Festival Aurora");
        var maré = await Catalog.AddEventAsync("Noite da Maré");
        var buyer = await BuyerSession.SignUpAsync(Api);
        await buyer.PlacedAsync(aurora, 1);
        var inMaré = await buyer.PlacedAsync(maré, 1);

        var orders = await ListAsync(await AdminAsync(), $"?eventId={maré.Id}");

        orders.ShouldHaveSingleItem().Id.ShouldBe(inMaré.Id);
    }

    [Fact]
    public async Task Narrowed_by_status_as_the_order_reads_now_an_overdue_one_being_expired()
    {
        var @event = await Catalog.AddEventAsync();
        var overdue = await (await BuyerSession.SignUpAsync(Api, "ana@example.com")).PlacedAsync(@event, 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(18));
        var pending = await (await BuyerSession.SignUpAsync(Api, "bruno@example.com")).PlacedAsync(@event, 1);
        var admin = await AdminAsync();

        var expired = await ListAsync(admin, "?status=Expired");
        var awaiting = await ListAsync(admin, "?status=AwaitingPayment");

        expired.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            o => o.Id.ShouldBe(overdue.Id),
            o => o.Status.ShouldBe("Expired"));
        awaiting.ShouldHaveSingleItem().Id.ShouldBe(pending.Id);
    }

    [Fact]
    public async Task Narrowed_by_part_of_the_code_ignoring_case()
    {
        var @event = await Catalog.AddEventAsync();
        var wanted = await (await BuyerSession.SignUpAsync(Api, "ana@example.com")).PlacedAsync(@event, 1);
        await (await BuyerSession.SignUpAsync(Api, "bruno@example.com")).PlacedAsync(@event, 1);

        var orders = await ListAsync(await AdminAsync(), $"?code={wanted.Code[3..7].ToLowerInvariant()}");

        orders.ShouldHaveSingleItem().Id.ShouldBe(wanted.Id);
    }

    [Fact]
    public async Task An_unknown_status_is_a_bad_request()
    {
        (await (await AdminAsync()).GetAsync("/api/admin/orders?status=Lost")).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    private Task<Browser> AdminAsync() => new AdminArrangement(Api).SignInAsAdminAsync();

    private static async Task<IReadOnlyList<AdminOrderListItemBody>> ListAsync(Browser admin, string query)
    {
        var response = await admin.GetAsync($"/api/admin/orders{query}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<IReadOnlyList<AdminOrderListItemBody>>(
            TestContext.Current.CancellationToken))!;
    }
}
