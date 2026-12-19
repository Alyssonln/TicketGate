using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Payments;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Orders;
using TicketGate.Domain.Events;

namespace TicketGate.Api.IntegrationTests.Orders;

/// <summary>
/// A Buyer who does not pay in time loses the Reservation: the sweep expires the Order and its Tickets go back on
/// sale. Before that, it asks the Pix provider, so a payment whose webhook was lost still pays the Order.
/// </summary>
public sealed class ExpirySweepTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);

    [Fact]
    public async Task The_sweep_expires_overdue_orders_and_puts_their_tickets_back_on_sale()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        var first = await ana.PlacedAsync(@event, 2);
        var second = await bruno.PlacedAsync(@event, 3);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        var sweep = await SweepAsync();

        sweep.ShouldBe(new ExpirySweepResult(Expired: 2, Paid: 0, ProviderUnavailable: false));
        (await BuyerSession.ReadAsync(await ana.GetAsync(first.Id))).Status.ShouldBe("Expired");
        (await BuyerSession.ReadAsync(await bruno.GetAsync(second.Id))).Status.ShouldBe("Expired");
        (await AvailableAsync(@event)).ShouldBe(100);
    }

    [Fact]
    public async Task Orders_still_within_their_reservation_are_left_alone()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);
        Api.Clock.Advance(TimeSpan.FromMinutes(16));

        var sweep = await SweepAsync();

        sweep.ShouldBe(new ExpirySweepResult(0, 0, ProviderUnavailable: false));
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("AwaitingPayment");
        (await AvailableAsync(@event)).ShouldBe(98);
    }

    [Fact]
    public async Task A_charge_paid_without_a_webhook_pays_the_order_instead_of_expiring_it()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);
        var pix = PixWebhooks.PixFor(order, Api.Clock.GetUtcNow().AddMinutes(5));
        Api.PixGateway.PayWithoutWebhook(pix.Txid, pix.EndToEndId, pix.Horario);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        var sweep = await SweepAsync();

        sweep.ShouldBe(new ExpirySweepResult(Expired: 0, Paid: 1, ProviderUnavailable: false));
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Paid");
        (await buyer.TicketsAsync()).Count.ShouldBe(2);
        (await AvailableAsync(@event)).ShouldBe(98);

        // The webhook turning up after all is a repeat of the same Pix.
        (await Pix.NotifyAsync(pix)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await buyer.TicketsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task While_the_gateway_is_down_an_overdue_order_waits_for_the_next_sweep()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));
        Api.PixGateway.Unavailable = true;

        (await SweepAsync()).ShouldBe(new ExpirySweepResult(Expired: 0, Paid: 0, ProviderUnavailable: true));
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Expired");
        (await AvailableAsync(@event)).ShouldBe(99);

        Api.PixGateway.Unavailable = false;
        (await SweepAsync()).ShouldBe(new ExpirySweepResult(Expired: 1, Paid: 0, ProviderUnavailable: false));
        (await AvailableAsync(@event)).ShouldBe(100);
    }

    [Fact]
    public async Task An_overdue_reservation_does_not_keep_the_last_tickets_from_another_buyer()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 2)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        var overdue = await ana.PlacedAsync(@event, 2);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        var response = await bruno.PlaceAsync(@event, 2);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BuyerSession.ReadAsync(await ana.GetAsync(overdue.Id))).Status.ShouldBe("Expired");
        (await AvailableAsync(@event)).ShouldBe(0);
    }

    [Fact]
    public async Task An_overdue_reservation_whose_pix_was_paid_is_not_given_to_another_buyer()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 2)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        var paid = await ana.PlacedAsync(@event, 2);
        var pix = PixWebhooks.PixFor(paid, Api.Clock.GetUtcNow().AddMinutes(5));
        Api.PixGateway.PayWithoutWebhook(pix.Txid, pix.EndToEndId, pix.Horario);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        var response = await bruno.PlaceAsync(@event, 2);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BuyerSession.ReadAsync(await ana.GetAsync(paid.Id))).Status.ShouldBe("Paid");
        (await ana.TicketsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Payment_and_expiry_at_the_same_time_settle_each_order_once_and_keep_the_stock_right()
    {
        const int Orders = 20;
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var placed = new List<(BuyerSession Buyer, OrderBody Order)>();
        for (var i = 0; i < Orders; i++)
        {
            var buyer = await BuyerSession.SignUpAsync(Api, $"comprador{i}@example.com");
            placed.Add((buyer, await buyer.PlacedAsync(@event, 2)));
        }

        // Each Pix was paid a second before its Reservation ended, and its webhook arrives as the sweep runs.
        var pix = placed.Select(p => PixWebhooks.PixFor(p.Order, p.Order.ExpiresAt.AddSeconds(-1))).ToList();
        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        using var start = new SemaphoreSlim(0);
        var webhooks = pix.Select(async p =>
        {
            await start.WaitAsync(TestContext.Current.CancellationToken);
            return await Pix.NotifyAsync(p);
        }).ToList();
        var sweeps = Enumerable.Range(0, 3).Select(async _ =>
        {
            await start.WaitAsync(TestContext.Current.CancellationToken);
            return await SweepAsync();
        }).ToList();
        start.Release(webhooks.Count + sweeps.Count);
        (await Task.WhenAll(webhooks)).ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        var swept = await Task.WhenAll(sweeps);

        var statuses = new List<string>();
        var tickets = 0;
        foreach (var (buyer, order) in placed)
        {
            var status = (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status;
            status.ShouldBeOneOf("Paid", "Expired");
            statuses.Add(status);
            var held = (await buyer.TicketsAsync()).Count;
            held.ShouldBe(status == "Paid" ? 2 : 0);
            tickets += held;
        }

        var paid = statuses.Count(s => s == "Paid");
        swept.Sum(s => s.Expired).ShouldBe(Orders - paid);
        swept.Sum(s => s.Paid).ShouldBe(0); // Nothing was paid at the provider without its webhook.
        (await AvailableAsync(@event)).ShouldBe(100 - tickets);
    }


    [Theory]
    [InlineData(15)] // The Charge expired; the Reservation has its margin left.
    [InlineData(17)]
    public async Task Ordering_again_after_an_overdue_order_that_was_paid_brings_back_the_paid_order(int minutesLater)
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var paid = await buyer.PlacedAsync(@event, 2);
        var pix = PixWebhooks.PixFor(paid, Api.Clock.GetUtcNow().AddMinutes(5));
        Api.PixGateway.PayWithoutWebhook(pix.Txid, pix.EndToEndId, pix.Horario);
        Api.Clock.Advance(TimeSpan.FromMinutes(minutesLater));

        var response = await buyer.PlaceAsync(@event, 2);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var order = await BuyerSession.ReadAsync(response);
        order.Id.ShouldBe(paid.Id);
        order.Status.ShouldBe("Paid");
        Api.PixGateway.Created.Count.ShouldBe(1);
    }

    [Fact]
    public async Task When_the_gateway_is_down_an_overdue_reservation_cannot_be_freed_and_the_order_is_unavailable()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 2)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        var overdue = await ana.PlacedAsync(@event, 2);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));
        Api.PixGateway.Unavailable = true;

        var response = await bruno.PlaceAsync(@event, 2);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await BuyerSession.ProblemAsync(response)).Code.ShouldBe("PaymentUnavailable");
        Api.PixGateway.Unavailable = false;
        (await BuyerSession.ReadAsync(await ana.GetAsync(overdue.Id))).Status.ShouldBe("Expired");
        (await AvailableAsync(@event)).ShouldBe(0);
    }

    [Fact]
    public async Task The_sweep_and_the_late_webhook_of_the_same_pix_pay_each_order_once()
    {
        const int Orders = 20;
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var placed = new List<(BuyerSession Buyer, OrderBody Order, PixBody Pix)>();
        for (var i = 0; i < Orders; i++)
        {
            var buyer = await BuyerSession.SignUpAsync(Api, $"comprador{i}@example.com");
            var order = await buyer.PlacedAsync(@event, 2);
            var pix = PixWebhooks.PixFor(order, Api.Clock.GetUtcNow().AddMinutes(5));
            Api.PixGateway.PayWithoutWebhook(pix.Txid, pix.EndToEndId, pix.Horario);
            placed.Add((buyer, order, pix));
        }

        Api.Clock.Advance(TimeSpan.FromMinutes(17));

        using var start = new SemaphoreSlim(0);
        var webhooks = placed.Select(async p =>
        {
            await start.WaitAsync(TestContext.Current.CancellationToken);
            return await Pix.NotifyAsync(p.Pix);
        }).ToList();
        var sweeps = Enumerable.Range(0, 3).Select(async _ =>
        {
            await start.WaitAsync(TestContext.Current.CancellationToken);
            return await SweepAsync();
        }).ToList();
        start.Release(webhooks.Count + sweeps.Count);
        (await Task.WhenAll(webhooks)).ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        var swept = await Task.WhenAll(sweeps);

        swept.Sum(s => s.Expired).ShouldBe(0);
        foreach (var (buyer, order, _) in placed)
        {
            (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Paid");
            (await buyer.TicketsAsync()).Count.ShouldBe(2);
        }

        (await AvailableAsync(@event)).ShouldBe(100 - (2 * Orders));
    }
    private async Task<ExpirySweepResult> SweepAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<ExpireOverdueOrdersCommand, ExpirySweepResult>>()
            .HandleAsync(new ExpireOverdueOrdersCommand(), TestContext.Current.CancellationToken);
    }

    private async Task<int> AvailableAsync(Event @event)
    {
        var details = await Api.CreateClient().GetFromJsonAsync<EventDetailsBody>(
            new Uri($"/api/events/{@event.Id}", UriKind.Relative), TestContext.Current.CancellationToken);
        return details!.TicketTypes.Single().Available;
    }
}
