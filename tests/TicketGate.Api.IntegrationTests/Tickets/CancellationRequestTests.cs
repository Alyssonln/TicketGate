using System.Net;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Admin;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;

namespace TicketGate.Api.IntegrationTests.Tickets;

/// <summary>
/// A Buyer asks to cancel a Ticket until its Event starts; an Administrator approves (the Ticket is cancelled, its
/// unit goes back on sale and its price back to the Buyer by Pix) or refuses with a reason (it is Valid again). The
/// Event starting refuses what is still pending. The Buyer follows it all in "Meus ingressos".
/// </summary>
public sealed class CancellationRequestTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CancellationArrangement Cancellations => new(Api);

    [Fact]
    public async Task The_buyer_asks_with_an_optional_reason_and_the_ticket_waits_without_its_qr()
    {
        var (buyer, _, _, _, ticket) = await Cancellations.PaidTicketAsync();

        var response = await CancellationArrangement.RequestAsync(buyer, ticket.Id, "  Não vou poder ir ");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var shown = await BuyerSession.ReadTicketAsync(response);
        shown.Status.ShouldBe("CancellationRequested");
        shown.QrCode.ShouldBeNull();
        shown.Cancellation.ShouldBe(new TicketCancellationBody("Pending", "Não vou poder ir", null, Api.Clock.GetUtcNow(), null));
        (await CancellationArrangement.TicketAsync(buyer, ticket.Id)).Cancellation!.Status.ShouldBe("Pending");
    }

    [Fact]
    public async Task Asking_again_while_pending_is_a_conflict()
    {
        var (buyer, _, _, _, ticket) = await Cancellations.PaidTicketAsync();
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);

        (await CancellationArrangement.RequestAsync(buyer, ticket.Id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Once_the_event_has_started_it_can_no_longer_be_asked()
    {
        var (buyer, _, _, _, ticket) = await Cancellations.PaidTicketAsync(eventStartsAt: Api.Clock.GetUtcNow().AddHours(2));
        Api.Clock.Advance(TimeSpan.FromHours(2));

        var response = await CancellationArrangement.RequestAsync(buyer, ticket.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BuyerSession.ProblemAsync(response)).Code.ShouldBe("EventStarted");
    }

    [Fact]
    public async Task Another_buyers_ticket_is_not_found()
    {
        var (_, _, _, _, ticket) = await Cancellations.PaidTicketAsync();
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");

        (await CancellationArrangement.RequestAsync(bruno, ticket.Id)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_administrators_queue_shows_what_is_pending_oldest_first()
    {
        var (buyer, @event, order, _, ticket) = await Cancellations.PaidTicketAsync(quantity: 2);
        await buyer.SetHolderAsync(ticket.Id, "Bruno Lima", null);
        await CancellationArrangement.RequestAsync(buyer, ticket.Id, "Viagem");
        var requestedAt = Api.Clock.GetUtcNow();
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = (await buyer.TicketsAsync()).Single(t => t.Id != ticket.Id);
        await CancellationArrangement.RequestAsync(buyer, second.Id);

        var queue = await CancellationArrangement.QueueAsync(await AdminAsync());

        queue.Select(r => r.TicketId).ShouldBe([ticket.Id, second.Id]);
        queue[0].ShouldBe(new PendingCancellationBody(
            queue[0].Id, ticket.Id, order.Id, order.Code, @event.Id, "Festival Aurora", @event.Schedule.StartsAt,
            "America/Sao_Paulo", "Pista", 180m, "Ana Souza", "ana@example.com", "Bruno Lima", "Viagem", requestedAt));
    }

    [Fact]
    public async Task Approving_cancels_the_ticket_returns_its_unit_and_gives_its_price_back_from_the_pix_that_paid()
    {
        var (buyer, @event, order, pix, ticket) = await Cancellations.PaidTicketAsync(quantity: 2);
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);
        var admin = await AdminAsync();
        var request = (await CancellationArrangement.QueueAsync(admin)).Single();
        Api.Clock.Advance(TimeSpan.FromMinutes(10));

        var response = await CancellationArrangement.ApproveAsync(admin, request.Id);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var shown = await CancellationArrangement.TicketAsync(buyer, ticket.Id);
        shown.Status.ShouldBe("Cancelled");
        shown.Cancellation!.ShouldSatisfyAllConditions(
            c => c.Status.ShouldBe("Approved"),
            c => c.DecidedAt.ShouldBe(Api.Clock.GetUtcNow()));
        shown.Refund!.ShouldSatisfyAllConditions(r => r.Amount.ShouldBe(180m), r => r.Status.ShouldBe("Requested"));
        (await Cancellations.AvailableAsync(@event)).ShouldBe(99);
        var refund = Api.PixGateway.Refunds.ShouldHaveSingleItem();
        (refund.EndToEndId, refund.Amount).ShouldBe((pix.EndToEndId, 180m));
        (await CancellationArrangement.QueueAsync(admin)).ShouldBeEmpty();
        (await CancellationArrangement.TicketAsync(buyer, (await buyer.TicketsAsync()).Single(t => t.Id != ticket.Id).Id))
            .Status.ShouldBe("Valid");

        var timeline = (await AdminOrderTimelineTests.OrderAsync(admin, order.Id)).Timeline;
        timeline.ShouldContain(new TimelineEntryBody(Api.Clock.GetUtcNow(), "AdminAction", "CancellationApproved", "Administradora Bia"));
        timeline.ShouldContain(e => e.Kind == "RefundRequested" && e.At == Api.Clock.GetUtcNow());
    }

    [Fact]
    public async Task Refusing_needs_a_reason_and_makes_the_ticket_valid_again_with_its_qr()
    {
        var (buyer, @event, _, _, ticket) = await Cancellations.PaidTicketAsync();
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);
        var admin = await AdminAsync();
        var request = (await CancellationArrangement.QueueAsync(admin)).Single();

        (await CancellationArrangement.RefuseAsync(admin, request.Id, " ")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var response = await CancellationArrangement.RefuseAsync(admin, request.Id, "Fora do prazo de arrependimento");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var shown = await CancellationArrangement.TicketAsync(buyer, ticket.Id);
        shown.Status.ShouldBe("Valid");
        shown.QrCode.ShouldNotBeNull();
        shown.Cancellation!.ShouldSatisfyAllConditions(
            c => c.Status.ShouldBe("Refused"),
            c => c.RefusalReason.ShouldBe("Fora do prazo de arrependimento"));
        shown.Refund.ShouldBeNull();
        (await Cancellations.AvailableAsync(@event)).ShouldBe(99);
        Api.PixGateway.Refunds.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_decided_request_is_not_decided_again()
    {
        var (buyer, _, _, _, ticket) = await Cancellations.PaidTicketAsync();
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);
        var admin = await AdminAsync();
        var request = (await CancellationArrangement.QueueAsync(admin)).Single();
        await CancellationArrangement.RefuseAsync(admin, request.Id, "Não");

        (await CancellationArrangement.ApproveAsync(admin, request.Id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CancellationArrangement.ApproveAsync(admin, Guid.CreateVersion7())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task When_the_event_starts_what_is_pending_is_refused_and_can_no_longer_be_approved()
    {
        var (buyer, _, _, _, ticket) = await Cancellations.PaidTicketAsync(eventStartsAt: Api.Clock.GetUtcNow().AddHours(2));
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);
        var admin = await AdminAsync();
        var request = (await CancellationArrangement.QueueAsync(admin)).Single();
        Api.Clock.Advance(TimeSpan.FromHours(2));

        (await CancellationArrangement.ApproveAsync(admin, request.Id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var refused = await Cancellations.StartedEventsSweepAsync();

        refused.ShouldBe(1);
        var shown = await CancellationArrangement.TicketAsync(buyer, ticket.Id);
        shown.Status.ShouldBe("Valid");
        shown.Cancellation!.ShouldSatisfyAllConditions(
            c => c.Status.ShouldBe("Refused"),
            c => c.RefusalReason.ShouldBe("O evento começou antes de a solicitação ser analisada."));
        (await CancellationArrangement.QueueAsync(admin)).ShouldBeEmpty();
        (await Cancellations.StartedEventsSweepAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Approvals_at_the_same_time_return_the_unit_and_ask_for_the_refund_once()
    {
        var (buyer, @event, _, _, ticket) = await Cancellations.PaidTicketAsync();
        await CancellationArrangement.RequestAsync(buyer, ticket.Id);
        Browser[] admins = [await AdminAsync(), await AdminAsync(), await AdminAsync()];
        var request = (await CancellationArrangement.QueueAsync(admins[0])).Single();

        var responses = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(i => CancellationArrangement.ApproveAsync(admins[i % admins.Length], request.Id)));

        responses.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(11);
        (await Cancellations.AvailableAsync(@event)).ShouldBe(100);
        Api.PixGateway.Refunds.Count.ShouldBe(1);
    }

    private Task<Browser> AdminAsync() => new AdminArrangement(Api).SignInAsAdminAsync();
}
