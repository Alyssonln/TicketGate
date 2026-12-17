using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Domain.Events;

namespace TicketGate.Api.IntegrationTests.Orders;

/// <summary>A Buyer gives up an Order awaiting payment; nobody reaches another Buyer's Orders.</summary>
public sealed class CancelOrderTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);

    [Fact]
    public async Task Giving_up_cancels_the_order_releases_its_stock_and_removes_its_charge()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 3);

        var response = await buyer.CancelAsync(order.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BuyerSession.ReadAsync(response)).Status.ShouldBe("Cancelled");
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Cancelled");
        (await AvailableAsync(@event)).ShouldBe(100);
        Api.PixGateway.Removed.ShouldBe([order.Id.ToString("N")]);
    }

    [Fact]
    public async Task After_giving_up_the_buyer_can_order_again()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 3);
        await buyer.CancelAsync(order.Id);

        var again = await buyer.PlaceAsync(@event, 1);

        again.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await AvailableAsync(@event)).ShouldBe(99);
    }

    [Fact]
    public async Task An_order_is_cancelled_once_and_its_stock_released_once()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 3);

        var attempts = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => buyer.CancelAsync(order.Id)));

        attempts.Count(a => a.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        attempts.Count(a => a.StatusCode == HttpStatusCode.Conflict).ShouldBe(4);
        (await AvailableAsync(@event)).ShouldBe(100);
    }

    [Fact]
    public async Task An_expired_order_cannot_be_given_up()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        var response = await buyer.CancelAsync(order.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Expired");
    }

    [Fact]
    public async Task Another_buyers_order_is_not_found()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        var order = await ana.PlacedAsync(@event, 2);

        (await bruno.GetAsync(order.Id)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await bruno.CancelAsync(order.Id)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await BuyerSession.ReadAsync(await ana.GetAsync(order.Id))).Status.ShouldBe("AwaitingPayment");
    }

    [Fact]
    public async Task An_unknown_order_is_not_found()
    {
        var buyer = await BuyerSession.SignUpAsync(Api);

        (await buyer.GetAsync(Guid.CreateVersion7())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Without_a_session_an_order_is_unauthorized()
    {
        var response = await new Accounts.Browser(Api.CreateClient()).GetAsync($"/api/orders/{Guid.CreateVersion7()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<int> AvailableAsync(Event @event)
    {
        var details = await Api.CreateClient().GetFromJsonAsync<EventDetailsBody>(
            new Uri($"/api/events/{@event.Id}", UriKind.Relative), TestContext.Current.CancellationToken);
        return details!.TicketTypes.Single().Available;
    }
}
