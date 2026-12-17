using System.Net;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;

namespace TicketGate.Api.IntegrationTests.Payments;

/// <summary>
/// The Pix provider tells the platform a Charge was paid: the Order becomes Paid and its Tickets are issued, once,
/// however many times (and however simultaneously) the provider says it.
/// </summary>
public sealed class PixWebhookTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);

    [Fact]
    public async Task A_signed_webhook_pays_the_order_and_issues_one_ticket_per_unit()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 3);
        Api.Clock.Advance(TimeSpan.FromMinutes(2));

        var response = await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Paid");
        var tickets = await buyer.TicketsAsync();
        tickets.Count.ShouldBe(3);
        tickets.ShouldAllBe(t => t.Status == "Valid" && t.TicketTypeName == "Pista" && t.OrderCode == order.Code);
        tickets.ShouldAllBe(t => t.EventId == @event.Id && t.EventName == @event.Name);
        tickets.Select(t => t.QrCode).Distinct().Count().ShouldBe(3);
        tickets.ShouldAllBe(t => t.QrCode != null && t.QrCode.Length >= 22);
    }

    [Fact]
    public async Task A_ticket_shows_the_same_qr_every_time()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        await Pix.PayAsync(await buyer.PlacedAsync(@event, 1));

        var first = (await buyer.TicketsAsync()).Single();
        var again = (await buyer.TicketsAsync()).Single();

        again.QrCode.ShouldBe(first.QrCode);
    }

    [Fact]
    public async Task A_webhook_with_a_wrong_signature_is_refused_and_changes_nothing()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);

        var response = await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()), secret: "segredo-errado");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("AwaitingPayment");
        (await buyer.TicketsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_webhook_without_a_signature_is_refused()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/webhooks/pix", UriKind.Relative))
        {
            Content = new StringContent("""{"pix":[]}""", System.Text.Encoding.UTF8, "application/json"),
        };

        var response = await Api.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_webhook_signed_too_long_ago_is_refused_as_a_replay()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        var pix = PixWebhooks.PixFor(order, Api.Clock.GetUtcNow());

        var response = await Pix.NotifyAsync(pix, signedAt: Api.Clock.GetUtcNow().AddMinutes(-10));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("AwaitingPayment");
    }

    [Fact]
    public async Task A_repeated_webhook_is_acknowledged_without_issuing_tickets_again()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);
        var pix = PixWebhooks.PixFor(order, Api.Clock.GetUtcNow());
        await Pix.NotifyAsync(pix);

        var again = await Pix.NotifyAsync(pix);

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await buyer.TicketsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Duplicate_webhooks_at_the_same_time_issue_the_tickets_once()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 3);
        var pix = PixWebhooks.PixFor(order, Api.Clock.GetUtcNow());

        using var start = new SemaphoreSlim(0);
        var deliveries = Enumerable.Range(0, 10).Select(async _ =>
        {
            await start.WaitAsync(TestContext.Current.CancellationToken);
            return await Pix.NotifyAsync(pix);
        }).ToList();
        start.Release(deliveries.Count);
        var responses = await Task.WhenAll(deliveries);

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        (await buyer.TicketsAsync()).Count.ShouldBe(3);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Paid");
    }

    [Fact]
    public async Task A_pix_paid_after_the_reservation_ended_does_not_pay_the_order()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(18));

        var response = await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Expired");
        (await buyer.TicketsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pix_for_a_cancelled_order_does_not_pay_it()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await buyer.CancelAsync(order.Id);

        var response = await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Cancelled");
        (await buyer.TicketsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pix_for_an_unknown_charge_is_acknowledged()
    {
        var response = await Pix.NotifyAsync(
            new PixBody(PixWebhooks.NewEndToEndId(), "naoexisteessacobrancanaplataforma", "37.00", Api.Clock.GetUtcNow()));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_buyer_sees_only_their_own_tickets()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        await Pix.PayAsync(await ana.PlacedAsync(@event, 2));

        (await bruno.TicketsAsync()).ShouldBeEmpty();
        (await ana.TicketsAsync()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Without_a_session_tickets_are_unauthorized()
    {
        var response = await new Accounts.Browser(Api.CreateClient()).GetAsync("/api/tickets");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
