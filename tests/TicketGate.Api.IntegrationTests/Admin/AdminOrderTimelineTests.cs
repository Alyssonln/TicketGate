using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Api.IntegrationTests.Payments;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Auditing;
using TicketGate.Application.Orders;

namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>
/// The Administrator opens any Order and sees exactly what happened to it, in order: placed, Charge issued, each Pix
/// heard of (repeats ignored included), paid / expired / given up, Tickets issued, Devoluções, Administrators' actions.
/// </summary>
public sealed class AdminOrderTimelineTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);

    [Fact]
    public async Task A_paid_order_shows_its_pix_its_tickets_and_the_repeated_webhook_it_ignored()
    {
        var @event = await Catalog.AddEventAsync("Festival Aurora", ticketTypes: [("Pista", 180m, 100)]);
        var placedAt = Api.Clock.GetUtcNow();
        var order = await (await BuyerSession.SignUpAsync(Api, "ana@example.com")).PlacedAsync(@event, 2);
        Api.Clock.Advance(TimeSpan.FromMinutes(3));
        var pix = await Pix.PayAsync(order);
        var paidAt = Api.Clock.GetUtcNow();
        Api.Clock.Advance(TimeSpan.FromSeconds(30));
        (await Pix.NotifyAsync(pix)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var shown = await OrderAsync(await AdminAsync(), order.Id);

        shown.ShouldSatisfyAllConditions(
            o => o.Code.ShouldBe(order.Code),
            o => o.Status.ShouldBe("Paid"),
            o => o.EventName.ShouldBe("Festival Aurora"),
            o => (o.BuyerName, o.BuyerEmail).ShouldBe(("Ana Souza", "ana@example.com")),
            o => o.Items.ShouldBe([new AdminOrderItemBody("Pista", 180m, 2)]),
            o => o.Total.ShouldBe(360m));
        shown.Timeline.Select(e => (e.At, e.Kind)).ShouldBe(
        [
            (placedAt, "OrderPlaced"),
            (placedAt, "ChargeIssued"),
            (paidAt, "PixReceived"),
            (paidAt, "Paid"),
            (paidAt, "TicketsIssued"),
            (paidAt.AddSeconds(30), "DuplicatePixIgnored"),
        ]);
        shown.Timeline.Single(e => e.Kind == "PixReceived").Detail!.ShouldContain(pix.EndToEndId);
        shown.Timeline.Single(e => e.Kind == "DuplicatePixIgnored").Detail!.ShouldContain(pix.EndToEndId);
        shown.Timeline.Single(e => e.Kind == "TicketsIssued").Detail.ShouldBe("2 ingressos");
    }

    [Fact]
    public async Task A_pix_whose_webhook_was_lost_shows_as_reconciled()
    {
        var @event = await Catalog.AddEventAsync();
        var order = await (await BuyerSession.SignUpAsync(Api)).PlacedAsync(@event, 1);
        var pix = PixWebhooks.PixFor(order, Api.Clock.GetUtcNow().AddMinutes(5));
        Api.PixGateway.PayWithoutWebhook(pix.Txid, pix.EndToEndId, pix.Horario);
        Api.Clock.Advance(TimeSpan.FromMinutes(17));
        await ExpirySweepAsync();

        var shown = await OrderAsync(await AdminAsync(), order.Id);

        shown.Status.ShouldBe("Paid");
        shown.Timeline.Select(e => e.Kind).ShouldBe(["OrderPlaced", "ChargeIssued", "PixReconciled", "Paid", "TicketsIssued"]);
        shown.Timeline.Single(e => e.Kind == "PixReconciled").At.ShouldBe(Api.Clock.GetUtcNow());
    }

    [Fact]
    public async Task A_pix_after_the_buyer_gave_up_shows_the_refund_until_it_is_completed()
    {
        var @event = await Catalog.AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        var cancelledAt = Api.Clock.GetUtcNow();
        (await buyer.CancelAsync(order.Id)).StatusCode.ShouldBe(HttpStatusCode.OK);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        var pix = await Pix.PayAsync(order);
        var refund = Api.PixGateway.Refunds.Single();
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        (await Pix.NotifyRefundAsync(pix, refund.RefundId, refund.Amount, Api.Clock.GetUtcNow())).StatusCode
            .ShouldBe(HttpStatusCode.OK);

        var shown = await OrderAsync(await AdminAsync(), order.Id);

        shown.Status.ShouldBe("Cancelled");
        shown.Timeline.Select(e => e.Kind).ShouldBe(
            ["OrderPlaced", "ChargeIssued", "Cancelled", "PixReceived", "RefundRequested", "RefundCompleted"]);
        shown.Timeline.Single(e => e.Kind == "Cancelled").At.ShouldBe(cancelledAt);
        shown.Timeline.Single(e => e.Kind == "RefundCompleted").At.ShouldBe(Api.Clock.GetUtcNow());
    }

    [Fact]
    public async Task An_order_past_its_reservation_reads_expired_when_its_reservation_ended_before_any_sweep()
    {
        var @event = await Catalog.AddEventAsync();
        var order = await (await BuyerSession.SignUpAsync(Api)).PlacedAsync(@event, 1);
        Api.Clock.Advance(TimeSpan.FromMinutes(30));

        var shown = await OrderAsync(await AdminAsync(), order.Id);

        shown.Status.ShouldBe("Expired");
        shown.Timeline.Select(e => (e.At, e.Kind)).Last().ShouldBe((order.ExpiresAt, "Expired"));
    }

    [Fact]
    public async Task Administrators_actions_on_the_order_or_its_tickets_show_with_who_did_them()
    {
        var @event = await Catalog.AddEventAsync();
        var buyer = await BuyerSession.SignUpAsync(Api);
        var order = await buyer.PlacedAsync(@event, 1);
        await Pix.PayAsync(order);
        var ticket = (await buyer.TicketsAsync()).Single();
        var admin = await AdminAsync();
        var adminId = (await admin.Client.GetFromJsonAsync<MeBody>(
            new Uri("/api/me", UriKind.Relative), TestContext.Current.CancellationToken))!.Id;
        Api.Clock.Advance(TimeSpan.FromMinutes(10));
        await RecordAuditAsync(new AuditEntry(Guid.CreateVersion7(), Api.Clock.GetUtcNow(), adminId, "TicketCancelled", ticket.Id));

        var shown = await OrderAsync(admin, order.Id);

        shown.Timeline[^1].ShouldBe(
            new TimelineEntryBody(Api.Clock.GetUtcNow(), "AdminAction", "TicketCancelled", "Administradora Bia"));
    }

    [Fact]
    public async Task An_unknown_order_is_not_found()
    {
        (await (await AdminAsync()).GetAsync($"/api/admin/orders/{Guid.CreateVersion7()}")).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
    }

    private Task<Browser> AdminAsync() => new AdminArrangement(Api).SignInAsAdminAsync();

    internal static async Task<AdminOrderBody> OrderAsync(Browser admin, Guid orderId)
    {
        var response = await admin.GetAsync($"/api/admin/orders/{orderId}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<AdminOrderBody>(TestContext.Current.CancellationToken))!;
    }

    private async Task ExpirySweepAsync()
    {
        await using var scope = Api.Services.CreateAsyncScope();
        await scope.ServiceProvider
            .GetRequiredService<ICommandHandler<ExpireOverdueOrdersCommand, ExpirySweepResult>>()
            .HandleAsync(new ExpireOverdueOrdersCommand(), TestContext.Current.CancellationToken);
    }

    /// <summary>Records an Administrator's action the way the features that take one do (no Order action has one yet).</summary>
    private async Task RecordAuditAsync(AuditEntry entry)
    {
        await using var scope = Api.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IAuditLog>().Record(entry);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
