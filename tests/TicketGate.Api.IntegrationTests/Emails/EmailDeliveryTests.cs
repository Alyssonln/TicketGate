using System.Net;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Api.IntegrationTests.Payments;
using TicketGate.Application.Emails;

namespace TicketGate.Api.IntegrationTests.Emails;

/// <summary>
/// The outbox is delivered after the commits that wrote it: each message once, marked sent. A mail server that fails
/// only puts the message off, with a growing wait, until it is given up; the fact it tells of stands either way. So does
/// a fact whose e-mail cannot even be put together.
/// </summary>
public sealed class EmailDeliveryTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);
    private EmailArrangement Emails => new(Api);

    [Fact]
    public async Task Queued_emails_are_sent_once_and_marked_sent()
    {
        var buyer = await PaidBuyerAsync();

        var delivery = await Emails.DeliverAsync();

        delivery.ShouldBe(new EmailDeliveryResult(Sent: 2, Failed: 0));
        Api.EmailSender.Sent.Select(e => e.Kind).ShouldBe([EmailKind.OrderPlaced, EmailKind.OrderPaid]);
        Api.EmailSender.Sent.ShouldAllBe(e => e.To == "ana@example.com");
        (await Emails.OutboxAsync(buyer)).ShouldAllBe(e => e.SentAt == Api.Clock.GetUtcNow() && e.NextAttemptAt == null);

        (await Emails.DeliverAsync()).ShouldBe(new EmailDeliveryResult(Sent: 0, Failed: 0));
        Api.EmailSender.Sent.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_failing_mail_server_puts_the_email_off_with_a_growing_wait_and_the_order_stays_paid()
    {
        var buyer = await PaidBuyerAsync();
        Api.EmailSender.Fails = true;

        (await Emails.DeliverAsync()).ShouldBe(new EmailDeliveryResult(Sent: 0, Failed: 2));

        var orders = await buyer.TicketsAsync();
        orders.Count.ShouldBe(2);
        var pending = await Emails.OutboxAsync(buyer);
        pending.ShouldAllBe(e => e.SentAt == null && e.FailedAttempts == 1 && e.NextAttemptAt == Api.Clock.GetUtcNow().AddSeconds(30));

        // Not due yet: nothing is tried.
        (await Emails.DeliverAsync()).ShouldBe(new EmailDeliveryResult(Sent: 0, Failed: 0));

        // Due, and failing again: the wait doubles.
        Api.Clock.Advance(TimeSpan.FromSeconds(30));
        (await Emails.DeliverAsync()).Failed.ShouldBe(2);
        (await Emails.OutboxAsync(buyer)).ShouldAllBe(e => e.FailedAttempts == 2 && e.NextAttemptAt == Api.Clock.GetUtcNow().AddMinutes(1));

        // The server is back: sent.
        Api.EmailSender.Fails = false;
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        (await Emails.DeliverAsync()).ShouldBe(new EmailDeliveryResult(Sent: 2, Failed: 0));
        (await Emails.OutboxAsync(buyer)).ShouldAllBe(e => e.SentAt != null);
    }

    [Fact]
    public async Task An_email_that_keeps_failing_is_given_up_after_the_last_attempt()
    {
        var buyer = await PaidBuyerAsync();
        Api.EmailSender.Fails = true;

        for (var attempt = 1; attempt <= 8; attempt++)
        {
            (await Emails.DeliverAsync()).Failed.ShouldBe(2);
            Api.Clock.Advance(TimeSpan.FromDays(1));
        }

        (await Emails.OutboxAsync(buyer)).ShouldAllBe(e => e.SentAt == null && e.FailedAttempts == 8 && e.NextAttemptAt == null);
        Api.EmailSender.Fails = false;
        (await Emails.DeliverAsync()).ShouldBe(new EmailDeliveryResult(Sent: 0, Failed: 0));
    }

    [Fact]
    public async Task An_email_that_cannot_be_put_together_does_not_undo_the_payment()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);
        Api.EmailTemplatesFail = true;

        (await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()))).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await BuyerSession.ReadAsync(await buyer.GetAsync(order.Id))).Status.ShouldBe("Paid");
        (await buyer.TicketsAsync()).Count.ShouldBe(2);
        (await Emails.OutboxAsync(buyer)).Select(e => e.Kind).ShouldBe([EmailKind.OrderPlaced]);
    }

    /// <summary>Ana, whose Order of 2 Pista is paid: its "created" and "paid" e-mails are in the outbox.</summary>
    private async Task<BuyerSession> PaidBuyerAsync()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        await Pix.PayAsync(await buyer.PlacedAsync(@event, 2));
        return buyer;
    }
}
