using System.Net;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;

namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>Only an Administrator sees sales, every Buyer's Orders and their timelines, and searches Tickets.</summary>
public sealed class AdminSalesAuthorizationTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    public static TheoryData<string> Reads => ["sales", "orders", "order", "tickets"];

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task A_buyer_is_forbidden_even_for_their_own_order(string read)
    {
        var @event = await new CatalogArrangement(Api).AddEventAsync();
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);

        var response = await buyer.Browser.GetAsync(UrlOf(read, @event.Id, order));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task Without_a_session_it_is_unauthorized(string read)
    {
        var @event = await new CatalogArrangement(Api).AddEventAsync();
        var order = await (await BuyerSession.SignUpAsync(Api)).PlacedAsync(@event, 1);

        var response = await new Browser(Api.CreateClient()).GetAsync(UrlOf(read, @event.Id, order));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static string UrlOf(string read, Guid eventId, OrderBody order) => read switch
    {
        "sales" => $"/api/admin/events/{eventId}/sales",
        "orders" => $"/api/admin/orders?eventId={eventId}",
        "order" => $"/api/admin/orders/{order.Id}",
        "tickets" => $"/api/admin/tickets?search={order.Code}",
        _ => throw new ArgumentOutOfRangeException(nameof(read), read, null),
    };
}
