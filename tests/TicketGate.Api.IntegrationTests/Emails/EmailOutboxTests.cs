using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Admin;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Api.IntegrationTests.Payments;
using TicketGate.Api.IntegrationTests.Tickets;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Emails;
using TicketGate.Application.Orders;
using TicketGate.Application.Refunds;

namespace TicketGate.Api.IntegrationTests.Emails;

/// <summary>
/// Each business fact the Buyer hears of by e-mail puts exactly one message in the outbox, in the transaction that
/// records the fact: a repeat of the same fact (a retried request, a webhook again, a second sweep) adds nothing.
/// </summary>
public sealed class EmailOutboxTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);
    private CancellationArrangement Cancellations => new(Api);

    [Fact]
    public async Task Placing_an_order_queues_one_order_placed_email_to_the_buyer()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api, "ana@example.com");

        var first = await buyer.PlaceAsync(@event, 2, idempotencyKey: "mesma-tentativa");
        var order = await BuyerSession.ReadAsync(first);
        (await buyer.PlaceAsync(@event, 2, idempotencyKey: "mesma-tentativa")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var email = (await OutboxAsync(buyer)).ShouldHaveSingleItem();
        email.Kind.ShouldBe(EmailKind.OrderPlaced);
        email.SubjectId.ShouldBe(order.Id);
        email.To.ShouldBe("ana@example.com");
        email.Subject.ShouldContain(order.Code);
        email.SentAt.ShouldBeNull();
    }

    [Fact]
    public async Task A_paid_order_queues_one_payment_email_however_often_its_pix_is_notified()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 2);
        var pix = await Pix.PayAsync(order);

        (await Pix.NotifyAsync(pix)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var paid = (await OutboxAsync(buyer)).Where(e => e.Kind == EmailKind.OrderPaid).ShouldHaveSingleItem();
        paid.SubjectId.ShouldBe(order.Id);
        paid.Subject.ShouldContain(order.Code);
    }

    [Fact]
    public async Task An_expired_order_queues_one_expiry_email_however_many_sweeps_and_late_pix_come()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(18));

        (await ExpirySweepAsync()).Expired.ShouldBe(1);
        (await ExpirySweepAsync()).Expired.ShouldBe(0);
        (await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var expired = (await OutboxAsync(buyer)).Where(e => e.Kind == EmailKind.OrderExpired).ShouldHaveSingleItem();
        expired.SubjectId.ShouldBe(order.Id);
        expired.Subject.ShouldContain(order.Code);
    }

    [Fact]
    public async Task A_late_pix_that_expires_the_order_itself_queues_the_expiry_email()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(18));

        (await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ExpirySweepAsync()).Expired.ShouldBe(0);

        (await OutboxAsync(buyer)).Where(e => e.Kind == EmailKind.OrderExpired).ShouldHaveSingleItem().SubjectId.ShouldBe(order.Id);
    }

    [Fact]
    public async Task An_order_the_buyer_gives_up_queues_no_expiry_email()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);

        (await buyer.CancelAsync(order.Id)).StatusCode.ShouldBe(HttpStatusCode.OK);
        Api.Clock.Advance(TimeSpan.FromMinutes(18));
        await ExpirySweepAsync();

        (await OutboxAsync(buyer)).Select(e => e.Kind).ShouldBe([EmailKind.OrderPlaced]);
    }

    [Fact]
    public async Task A_completed_refund_queues_one_email_whether_the_webhook_or_the_sweep_says_so()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await buyer.CancelAsync(order.Id);
        var pix = PixWebhooks.PixFor(order, Api.Clock.GetUtcNow());
        await Pix.NotifyAsync(pix);
        var refund = Api.PixGateway.Refunds.Single();
        Api.PixGateway.CompleteRefund(refund.RefundId, Api.Clock.GetUtcNow());

        (await Pix.NotifyRefundAsync(pix, refund.RefundId, refund.Amount, Api.Clock.GetUtcNow())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Pix.NotifyRefundAsync(pix, refund.RefundId, refund.Amount, Api.Clock.GetUtcNow())).StatusCode.ShouldBe(HttpStatusCode.OK);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await RefundSweepAsync();

        var refunded = (await OutboxAsync(buyer)).Where(e => e.Kind == EmailKind.RefundCompleted).ShouldHaveSingleItem();
        refunded.SubjectId.ShouldBe(Guid.ParseExact(refund.RefundId, "N"));
        refunded.Subject.ShouldContain(order.Code);
    }

    [Fact]
    public async Task A_refund_the_provider_turns_down_queues_no_refund_email()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await buyer.CancelAsync(order.Id);
        Api.PixGateway.RefusesRefunds = true;

        await Pix.NotifyAsync(PixWebhooks.PixFor(order, Api.Clock.GetUtcNow()));

        (await OutboxAsync(buyer)).ShouldNotContain(e => e.Kind == EmailKind.RefundCompleted);
    }

    [Fact]
    public async Task An_approved_cancellation_queues_one_decision_email_even_if_approved_twice()
    {
        var (buyer, _, order, _, ticket) = await Cancellations.PaidTicketAsync();
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);
        var admin = await new AdminArrangement(Api).SignInAsAdminAsync();
        var request = (await CancellationArrangement.QueueAsync(admin)).Single();

        (await CancellationArrangement.ApproveAsync(admin, request.Id)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CancellationArrangement.ApproveAsync(admin, request.Id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var decided = (await OutboxAsync(buyer)).Where(e => e.Kind == EmailKind.CancellationDecided).ShouldHaveSingleItem();
        decided.SubjectId.ShouldBe(request.Id);
        decided.Subject.ShouldBe($"Cancelamento aprovado: ingresso do pedido {order.Code}");
    }

    [Fact]
    public async Task A_refused_cancellation_queues_one_decision_email()
    {
        var (buyer, _, order, _, ticket) = await Cancellations.PaidTicketAsync();
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);
        var admin = await new AdminArrangement(Api).SignInAsAdminAsync();
        var request = (await CancellationArrangement.QueueAsync(admin)).Single();

        (await CancellationArrangement.RefuseAsync(admin, request.Id, "Fora do prazo da política")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await CancellationArrangement.RefuseAsync(admin, request.Id, "De novo")).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var decided = (await OutboxAsync(buyer)).Where(e => e.Kind == EmailKind.CancellationDecided).ShouldHaveSingleItem();
        decided.SubjectId.ShouldBe(request.Id);
        decided.Subject.ShouldBe($"Cancelamento recusado: ingresso do pedido {order.Code}");
    }

    [Fact]
    public async Task A_request_refused_by_its_event_starting_queues_one_decision_email()
    {
        var (buyer, _, _, _, ticket) = await Cancellations.PaidTicketAsync(eventStartsAt: Api.Clock.GetUtcNow().AddHours(2));
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);
        Api.Clock.Advance(TimeSpan.FromHours(2));

        (await Cancellations.StartedEventsSweepAsync()).ShouldBe(1);
        (await Cancellations.StartedEventsSweepAsync()).ShouldBe(0);

        (await OutboxAsync(buyer)).Where(e => e.Kind == EmailKind.CancellationDecided).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Asking_to_cancel_queues_no_decision_email_yet()
    {
        var (buyer, _, _, _, ticket) = await Cancellations.PaidTicketAsync();

        await CancellationArrangement.RequestAsync(buyer, ticket.Id);

        (await OutboxAsync(buyer)).ShouldNotContain(e => e.Kind == EmailKind.CancellationDecided);
    }

    private async Task<RefundSweepResult> RefundSweepAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<SettleRefundsCommand, RefundSweepResult>>()
            .HandleAsync(new SettleRefundsCommand(), TestContext.Current.CancellationToken);
    }

    private async Task<ExpirySweepResult> ExpirySweepAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<ExpireOverdueOrdersCommand, ExpirySweepResult>>()
            .HandleAsync(new ExpireOverdueOrdersCommand(), TestContext.Current.CancellationToken);
    }

    /// <summary>What the outbox holds for this Buyer, oldest first.</summary>
    private async Task<IReadOnlyList<OutgoingEmail>> OutboxAsync(BuyerSession buyer)
    {
        var me = await buyer.Browser.GetAsync("/api/me");
        me.StatusCode.ShouldBe(HttpStatusCode.OK);
        var id = (await me.Content.ReadFromJsonAsync<MeBody>(TestContext.Current.CancellationToken))!.Id;

        await using var scope = Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEmailOutbox>()
            .ListForRecipientAsync(id, TestContext.Current.CancellationToken);
    }

    private sealed record MeBody(Guid Id);
}
