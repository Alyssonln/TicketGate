using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Domain;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Api.IntegrationTests.Orders;

/// <summary>A Buyer picks a Ticket Type and a quantity: the Order reserves the stock and a Pix Charge is issued.</summary>
public sealed partial class PlaceOrderTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private static readonly DateTimeOffset Now = CatalogArrangement.Now;

    private CatalogArrangement Catalog => new(Api);

    [Fact]
    public async Task An_order_reserves_the_tickets_and_comes_with_a_pix_charge()
    {
        var @event = await Catalog.AddEventAsync("Festival Aurora", ticketTypes: [("Pista", 180m, 100), ("VIP", 420.5m, 10)]);
        var (pista, vip) = (@event.TicketTypes[0], @event.TicketTypes[1]);
        var buyer = await BuyerSession.SignUpAsync(Api);

        var response = await buyer.PlaceAsync(new PlaceOrderBody(@event.Id, [new(pista.Id, 2), new(vip.Id, 1)]));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = await BuyerSession.ReadAsync(response);
        response.Headers.Location!.ToString().ShouldEndWith($"/api/orders/{order.Id}");
        order.Status.ShouldBe("AwaitingPayment");
        ReadableCode().IsMatch(order.Code).ShouldBeTrue(order.Code);
        order.EventId.ShouldBe(@event.Id);
        order.EventName.ShouldBe("Festival Aurora");
        order.Items.ShouldBe([
            new OrderItemBody(pista.Id, "Pista", 180m, 2, 360m),
            new OrderItemBody(vip.Id, "VIP", 420.5m, 1, 420.5m),
        ]);
        order.Total.ShouldBe(780.5m);
        // The Charge lasts 15 minutes; the Reservation two more, for a Pix already on its way.
        order.Charge.ShouldBe(new OrderChargeBody(PixGatewayDouble.BrCodeFor(order.Id.ToString("N")), Now.AddMinutes(15)));
        order.ExpiresAt.ShouldBe(Now.AddMinutes(17));

        Api.PixGateway.Created.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            charge => charge.Txid.ShouldBe(order.Id.ToString("N")),
            charge => charge.Amount.ShouldBe(780.5m),
            charge => charge.Lifetime.ShouldBe(TimeSpan.FromMinutes(15)),
            charge => charge.Description.ShouldBe($"Pedido {order.Code}"));
        (await AvailableAsync(@event)).ShouldBe([98, 9]);
    }

    [Fact]
    public async Task The_order_keeps_the_price_it_was_placed_at()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);

        await ChangePriceAsync(@event.TicketTypes[0], 250m);

        var read = await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id));
        read.Items.ShouldHaveSingleItem().UnitPrice.ShouldBe(180m);
        read.Total.ShouldBe(360m);
    }

    [Fact]
    public async Task Repeating_a_request_with_the_same_idempotency_key_returns_the_same_order()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var first = await BuyerSession.ReadAsync(await buyer.PlaceAsync(@event, 2, idempotencyKey: "tentativa-1"));

        var repeat = await buyer.PlaceAsync(@event, 2, idempotencyKey: "tentativa-1");

        repeat.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BuyerSession.ReadAsync(repeat)).Id.ShouldBe(first.Id);
        (await AvailableAsync(@event)).ShouldBe([98]);
        Api.PixGateway.Created.Count.ShouldBe(1);
    }

    [Fact]
    public async Task An_idempotency_key_belongs_to_its_buyer()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        var anas = await BuyerSession.ReadAsync(await ana.PlaceAsync(@event, 1, idempotencyKey: "mesma-chave"));

        var brunos = await bruno.PlaceAsync(@event, 1, idempotencyKey: "mesma-chave");

        brunos.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BuyerSession.ReadAsync(brunos)).Id.ShouldNotBe(anas.Id);
    }

    [Fact]
    public async Task An_idempotency_key_used_for_another_event_is_a_conflict()
    {
        var aurora = await Catalog.AddEventAsync("Aurora", ticketTypes: [("Pista", 180m, 100)]);
        var jazz = await Catalog.AddEventAsync("Jazz", ticketTypes: [("Plateia", 120m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        await buyer.PlaceAsync(aurora, 1, idempotencyKey: "mesma-chave");

        var reused = await buyer.PlaceAsync(jazz, 1, idempotencyKey: "mesma-chave");

        reused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BuyerSession.ProblemAsync(reused)).Code.ShouldBe("IdempotencyKeyReused");
        (await AvailableAsync(jazz)).ShouldBe([100]);
    }

    [Fact]
    public async Task With_an_order_awaiting_payment_a_new_attempt_returns_it()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var pending = await buyer.PlacedAsync(@event, 2);

        var again = await buyer.PlaceAsync(@event, 3);

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BuyerSession.ReadAsync(again)).ShouldSatisfyAllConditions(
            order => order.Id.ShouldBe(pending.Id),
            order => order.Items.ShouldHaveSingleItem().Quantity.ShouldBe(2));
        (await AvailableAsync(@event)).ShouldBe([98]);
    }

    [Fact]
    public async Task Once_the_pending_order_expired_a_new_one_can_be_placed_and_the_old_stock_comes_back()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var expired = await buyer.PlacedAsync(@event, 2);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        var response = await buyer.PlaceAsync(@event, 3);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BuyerSession.ReadAsync(response)).Id.ShouldNotBe(expired.Id);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(expired.Id))).Status.ShouldBe("Expired");
        (await AvailableAsync(@event)).ShouldBe([97]);
    }

    [Fact]
    public async Task Once_the_charge_expired_a_new_order_can_be_placed_though_the_reservation_has_its_margin_left()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 2)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var old = await buyer.PlacedAsync(@event, 2);

        Api.Clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        (await BuyerSession.ReadAsync(await buyer.PlaceAsync(@event, 2))).Id.ShouldBe(old.Id);

        // The Charge can no longer be paid; its Reservation would hold the last Tickets for two minutes more.
        Api.Clock.Advance(TimeSpan.FromSeconds(1));
        var response = await buyer.PlaceAsync(@event, 2);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = await BuyerSession.ReadAsync(response);
        order.Id.ShouldNotBe(old.Id);
        order.Charge!.ExpiresAt.ShouldBe(Api.Clock.GetUtcNow().AddMinutes(15));
        (await BuyerSession.ReadAsync(await buyer.GetAsync(old.Id))).Status.ShouldBe("Expired");
    }

    [Fact]
    public async Task An_order_past_its_expiry_reads_as_expired()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);

        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Expired");
    }

    [Fact]
    public async Task Asking_for_more_than_the_purchase_limit_says_how_many_can_still_be_bought()
    {
        var @event = await Catalog.AddEventAsync(purchaseLimit: 6, ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);

        var response = await buyer.PlaceAsync(@event, 7);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var problem = await BuyerSession.ProblemAsync(response);
        problem.Code.ShouldBe("PurchaseLimitExceeded");
        problem.CanStillBuy.ShouldBe(6);
        (await AvailableAsync(@event)).ShouldBe([100]);
    }

    [Fact]
    public async Task Tickets_already_bought_count_toward_the_purchase_limit()
    {
        var @event = await Catalog.AddEventAsync(purchaseLimit: 6, ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        await new Payments.PixWebhooks(Api).PayAsync(await buyer.PlacedAsync(@event, 4));

        var tooMany = await buyer.PlaceAsync(@event, 3);
        var enough = await buyer.PlaceAsync(@event, 2);

        tooMany.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await BuyerSession.ProblemAsync(tooMany)).CanStillBuy.ShouldBe(2);
        enough.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Without_enough_stock_nothing_is_reserved_and_the_buyer_learns_what_is_left()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100), ("VIP", 420m, 3)]);
        var (pista, vip) = (@event.TicketTypes[0], @event.TicketTypes[1]);
        var buyer = await BuyerSession.SignUpAsync(Api);

        var response = await buyer.PlaceAsync(new PlaceOrderBody(@event.Id, [new(pista.Id, 2), new(vip.Id, 4)]));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await BuyerSession.ProblemAsync(response);
        problem.Code.ShouldBe("StockUnavailable");
        problem.Remaining.ShouldBe([new RemainingStockBody(pista.Id, "Pista", 100), new RemainingStockBody(vip.Id, "VIP", 3)]);
        (await AvailableAsync(@event)).ShouldBe([100, 3]);
        Api.PixGateway.Created.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(5, "SalesNotOpen")]
    [InlineData(-1, "SalesClosed")]
    public async Task Orders_are_only_taken_while_sales_are_open(int startsInDays, string code)
    {
        var startsAt = Now.AddDays(startsInDays);
        var @event = await Catalog.AddEventAsync(
            startsAt: startsAt,
            salesStartAt: startsInDays > 0 ? startsAt.AddDays(-1) : null,
            ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);

        var response = await buyer.PlaceAsync(@event, 1);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BuyerSession.ProblemAsync(response)).Code.ShouldBe(code);
    }

    [Fact]
    public async Task A_draft_or_unknown_event_is_not_found()
    {
        var draft = await Catalog.AddEventAsync(published: false);
        var buyer = await BuyerSession.SignUpAsync(Api);

        (await buyer.PlaceAsync(draft, 1)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await buyer.PlaceAsync(new PlaceOrderBody(Guid.CreateVersion7(), [new(Guid.CreateVersion7(), 1)])))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_ticket_type_of_another_event_is_a_validation_problem()
    {
        var @event = await Catalog.AddEventAsync();
        var other = await Catalog.AddEventAsync("Outro");
        var buyer = await BuyerSession.SignUpAsync(Api);

        var response = await buyer.PlaceAsync(new PlaceOrderBody(@event.Id, [new(other.TicketTypes[0].Id, 1)]));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public async Task A_quantity_below_one_is_a_validation_problem(int quantity)
    {
        var @event = await Catalog.AddEventAsync();
        var buyer = await BuyerSession.SignUpAsync(Api);

        (await buyer.PlaceAsync(@event, quantity)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task When_the_pix_gateway_is_down_the_order_is_dropped_and_its_stock_released()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        Api.PixGateway.Unavailable = true;

        var response = await buyer.PlaceAsync(@event, 2);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await BuyerSession.ProblemAsync(response)).Code.ShouldBe("PaymentUnavailable");
        (await AvailableAsync(@event)).ShouldBe([100]);
        Api.PixGateway.Unavailable = false;
        (await buyer.PlaceAsync(@event, 2)).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Without_a_session_placing_an_order_is_unauthorized()
    {
        var @event = await Catalog.AddEventAsync();
        var anonymous = new BuyerSession(new Accounts.Browser(Api.CreateClient()));

        (await anonymous.PlaceAsync(@event, 1)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<IReadOnlyList<int>> AvailableAsync(Event @event)
    {
        var details = await Api.CreateClient().GetFromJsonAsync<EventDetailsBody>(
            new Uri($"/api/events/{@event.Id}", UriKind.Relative), TestContext.Current.CancellationToken);
        return [.. @event.TicketTypes.Select(t => details!.TicketTypes.Single(d => d.Id == t.Id).Available)];
    }

    private async Task ChangePriceAsync(TicketType ticketType, decimal price)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketGateDbContext>();
        await db.Set<TicketType>()
            .Where(t => t.Id == ticketType.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.Price, Money.Brl(price)), TestContext.Current.CancellationToken);
    }

    [GeneratedRegex("^TG-[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{6}$")]
    private static partial Regex ReadableCode();
}
