using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Orders;
using TicketGate.Application.Payments;
using TicketGate.Application.Refunds;
using TicketGate.Domain.Events;

namespace TicketGate.Api.IntegrationTests.Payments;

/// <summary>
/// A Pix that arrives after its Order ended (expired, given up) pays nothing: it is recorded and given back in full
/// (Devolução), the Order stays as it ended, and the Buyer sees that the money is coming back.
/// </summary>
public sealed class LatePixTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);

    [Fact]
    public async Task A_pix_for_an_expired_order_is_given_back_in_full_and_the_order_stays_expired()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);
        Api.Clock.Advance(TimeSpan.FromMinutes(18));
        await ExpirySweepAsync();
        var pix = PixWebhooks.PixFor(order, Api.Clock.GetUtcNow());

        var response = await Pix.NotifyAsync(pix);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var expired = await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id));
        expired.Status.ShouldBe("Expired");
        expired.Refund.ShouldBe(new OrderRefundBody(360m, "Requested", Api.Clock.GetUtcNow(), null));
        var refund = Api.PixGateway.Refunds.ShouldHaveSingleItem();
        refund.EndToEndId.ShouldBe(pix.EndToEndId);
        refund.Amount.ShouldBe(360m);
        (await buyer.TicketsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pix_for_a_cancelled_order_is_given_back_in_full()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await buyer.CancelAsync(order.Id);

        (await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var cancelled = await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id));
        cancelled.Status.ShouldBe("Cancelled");
        cancelled.Refund!.Amount.ShouldBe(180m);
        Api.PixGateway.Refunds.ShouldHaveSingleItem().Amount.ShouldBe(180m);
    }

    [Fact]
    public async Task A_pix_paid_after_the_reservation_ended_expires_the_order_before_any_sweep_and_is_given_back()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);
        Api.Clock.Advance(TimeSpan.FromMinutes(18));

        (await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()))).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Expired");
        (await AvailableAsync(@event)).ShouldBe(100);
        Api.PixGateway.Refunds.ShouldHaveSingleItem().Amount.ShouldBe(360m);
        (await ExpirySweepAsync()).Expired.ShouldBe(0);
    }

    [Fact]
    public async Task A_pix_of_an_order_the_buyer_already_replaced_is_given_back_and_the_new_order_stands()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var old = await buyer.PlacedAsync(@event, 1);
        // Paid in the Charge's last second, but neither the webhook nor the provider says so yet.
        var pix = PixWebhooks.PixFor(old, Api.Clock.GetUtcNow().AddMinutes(15).AddSeconds(-1));
        Api.Clock.Advance(TimeSpan.FromMinutes(15));
        var replacement = await buyer.PlacedAsync(@event, 1);

        (await Pix.NotifyAsync(pix)).StatusCode.ShouldBe(HttpStatusCode.OK);

        Api.PixGateway.Refunds.ShouldHaveSingleItem().EndToEndId.ShouldBe(pix.EndToEndId);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(old.Id))).Status.ShouldBe("Expired");
        (await BuyerSession.ReadAsync(await buyer.GetAsync(replacement.Id))).Status.ShouldBe("AwaitingPayment");
        (await AvailableAsync(@event)).ShouldBe(99);
    }

    [Fact]
    public async Task The_same_late_pix_notified_again_is_given_back_once()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await buyer.CancelAsync(order.Id);
        var pix = PixWebhooks.PixFor(order, Api.Clock.GetUtcNow());

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Pix.NotifyAsync(pix)));

        Api.PixGateway.Refunds.Count.ShouldBe(1);
        await RefundSweepAsync(after: TimeSpan.FromMinutes(1));
        Api.PixGateway.Refunds.Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_providers_webhook_completes_the_refund()
    {
        var (buyer, order, pix) = await LatePixAsync();
        var refund = Api.PixGateway.Refunds.Single();
        Api.Clock.Advance(TimeSpan.FromSeconds(5));

        var response = await Pix.NotifyRefundAsync(pix, refund.RefundId, refund.Amount, Api.Clock.GetUtcNow());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var shown = (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Refund!;
        shown.Status.ShouldBe("Completed");
        shown.CompletedAt.ShouldBe(Api.Clock.GetUtcNow());

        // The same notice again changes nothing.
        (await Pix.NotifyRefundAsync(pix, refund.RefundId, refund.Amount, Api.Clock.GetUtcNow().AddSeconds(9)))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Refund!.CompletedAt.ShouldBe(shown.CompletedAt);
    }

    [Fact]
    public async Task A_refund_whose_webhook_was_lost_is_completed_by_the_refund_sweep()
    {
        var (buyer, order, _) = await LatePixAsync();
        Api.PixGateway.CompleteRefund(Api.PixGateway.Refunds.Single().RefundId, Api.Clock.GetUtcNow().AddSeconds(5));

        var sweep = await RefundSweepAsync(after: TimeSpan.FromMinutes(1));

        sweep.Completed.ShouldBe(1);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Refund!.Status.ShouldBe("Completed");
    }

    [Fact]
    public async Task While_the_provider_is_down_the_refund_waits_and_the_refund_sweep_asks_for_it_later()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await buyer.CancelAsync(order.Id);
        Api.PixGateway.Unavailable = true;

        (await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()))).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Refund!.Status.ShouldBe("Requested");
        Api.PixGateway.Unavailable = false;
        Api.PixGateway.Refunds.ShouldBeEmpty();

        await RefundSweepAsync(after: TimeSpan.FromMinutes(1));

        Api.PixGateway.Refunds.ShouldHaveSingleItem().Amount.ShouldBe(180m);
    }

    [Fact]
    public async Task A_refund_the_provider_turns_down_is_marked_failed()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await buyer.CancelAsync(order.Id);
        Api.PixGateway.RefusesRefunds = true;

        await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()));

        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Refund!.Status.ShouldBe("Failed");
    }

    [Fact]
    public async Task A_charge_found_paid_too_late_by_the_expiry_sweep_is_given_back()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        var pix = PixWebhooks.PixFor(order, order.ExpiresAt.AddSeconds(1));
        Api.PixGateway.PayWithoutWebhook(pix.Txid, pix.EndToEndId, pix.Horario);
        Api.Clock.Advance(TimeSpan.FromMinutes(18));

        var sweep = await ExpirySweepAsync();

        sweep.ShouldBe(new ExpirySweepResult(Expired: 1, Paid: 0, ProviderUnavailable: false));
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Expired");
        Api.PixGateway.Refunds.ShouldHaveSingleItem().EndToEndId.ShouldBe(pix.EndToEndId);
        (await AvailableAsync(@event)).ShouldBe(100);
    }

    [Fact]
    public async Task A_paid_order_shows_no_refund()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await Pix.PayAsync(order);

        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Refund.ShouldBeNull();
        Api.PixGateway.Refunds.ShouldBeEmpty();
    }

    private async Task<(BuyerSession Buyer, OrderBody Order, PixBody Pix)> LatePixAsync()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await buyer.CancelAsync(order.Id);
        var pix = await Pix.PayAsync(order);
        return (buyer, order, pix);
    }

    private async Task<ExpirySweepResult> ExpirySweepAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<ExpireOverdueOrdersCommand, ExpirySweepResult>>()
            .HandleAsync(new ExpireOverdueOrdersCommand(), TestContext.Current.CancellationToken);
    }

    /// <summary>Runs the refund sweep once <paramref name="after"/> has passed (it leaves alone what was just asked for).</summary>
    private async Task<RefundSweepResult> RefundSweepAsync(TimeSpan after)
    {
        Api.Clock.Advance(after);
        await using var scope = Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<SettleRefundsCommand, RefundSweepResult>>()
            .HandleAsync(new SettleRefundsCommand(), TestContext.Current.CancellationToken);
    }

    private async Task<int> AvailableAsync(Event @event)
    {
        var details = await Api.CreateClient().GetFromJsonAsync<EventDetailsBody>(
            new Uri($"/api/events/{@event.Id}", UriKind.Relative), TestContext.Current.CancellationToken);
        return details!.TicketTypes.Single().Available;
    }
}
