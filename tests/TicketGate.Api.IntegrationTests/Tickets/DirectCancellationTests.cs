using System.Net;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Admin;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;

namespace TicketGate.Api.IntegrationTests.Tickets;

/// <summary>
/// An Administrator cancels a Valid Ticket directly (e.g. fraud), saying why, with the same consequences as an
/// approved request: its unit back on sale, its price back by Pix, the action audited.
/// </summary>
public sealed class DirectCancellationTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CancellationArrangement Cancellations => new(Api);

    [Fact]
    public async Task It_needs_a_reason_and_cancels_returns_and_refunds_like_an_approval()
    {
        var (buyer, @event, order, pix, ticket) = await Cancellations.PaidTicketAsync();
        var admin = await AdminAsync();

        (await CancellationArrangement.CancelDirectlyAsync(admin, ticket.Id, null)).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
        var response = await CancellationArrangement.CancelDirectlyAsync(admin, ticket.Id, "Fraude no pagamento");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var shown = await CancellationArrangement.TicketAsync(buyer, ticket.Id);
        shown.Status.ShouldBe("Cancelled");
        shown.Refund!.Amount.ShouldBe(180m);
        (await Cancellations.AvailableAsync(@event)).ShouldBe(100);
        Api.PixGateway.Refunds.ShouldHaveSingleItem().EndToEndId.ShouldBe(pix.EndToEndId);
        (await AdminOrderTimelineTests.OrderAsync(admin, order.Id)).Timeline.ShouldContain(
            new TimelineEntryBody(Api.Clock.GetUtcNow(), "AdminAction", "TicketCancelled: Fraude no pagamento", "Administradora Bia"));
    }

    [Fact]
    public async Task A_ticket_no_longer_valid_cannot_be_cancelled_again()
    {
        var (_, _, _, _, ticket) = await Cancellations.PaidTicketAsync();
        var admin = await AdminAsync();
        await CancellationArrangement.CancelDirectlyAsync(admin, ticket.Id, "Fraude");

        var again = await CancellationArrangement.CancelDirectlyAsync(admin, ticket.Id, "Fraude");

        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        Api.PixGateway.Refunds.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_ticket_with_a_pending_request_is_decided_in_the_queue_instead()
    {
        var (buyer, _, _, _, ticket) = await Cancellations.PaidTicketAsync();
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);

        var response = await CancellationArrangement.CancelDirectlyAsync(await AdminAsync(), ticket.Id, "Fraude");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task An_unknown_ticket_is_not_found()
    {
        (await CancellationArrangement.CancelDirectlyAsync(await AdminAsync(), Guid.CreateVersion7(), "Fraude")).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_an_administrator_decides_or_cancels()
    {
        var (buyer, _, _, _, ticket) = await Cancellations.PaidTicketAsync();
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);
        var requestId = (await CancellationArrangement.QueueAsync(await AdminAsync())).Single().Id;
        var anonymous = new Browser(Api.CreateClient());

        foreach (var (browser, expected) in new[] { (buyer.Browser, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
        {
            (await browser.GetAsync("/api/admin/cancellation-requests")).StatusCode.ShouldBe(expected);
            (await CancellationArrangement.ApproveAsync(browser, requestId)).StatusCode.ShouldBe(expected);
            (await CancellationArrangement.RefuseAsync(browser, requestId, "Não")).StatusCode.ShouldBe(expected);
            (await CancellationArrangement.CancelDirectlyAsync(browser, ticket.Id, "Fraude")).StatusCode.ShouldBe(expected);
        }

        (await CancellationArrangement.TicketAsync(buyer, ticket.Id)).Status.ShouldBe("CancellationRequested");
    }

    private Task<Browser> AdminAsync() => new AdminArrangement(Api).SignInAsAdminAsync();
}
