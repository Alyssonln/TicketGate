using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Admin;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;

namespace TicketGate.Api.IntegrationTests.Tickets;

/// <summary>What a scan at the door answers.</summary>
public sealed record CheckInResultBody(
    bool Accepted,
    string? Refusal,
    string? TicketTypeName,
    string? HolderName,
    DateTimeOffset? CheckedInAt,
    DateTimeOffset? OpensAt);

/// <summary>
/// The Administrator picks the Event and scans (or types) a Ticket's code: a Valid Ticket of that Event enters once,
/// from 3 hours before the start until the end; anything else is refused with its reason.
/// </summary>
public sealed class CheckInHttpTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CancellationArrangement Tickets => new(Api);

    /// <summary>
    /// A day ahead: reaching it moves the clock less than a session lasts (14 days), so the Buyers' and
    /// Administrators' cookies still work at the door.
    /// </summary>
    private static readonly DateTimeOffset SoonStart = CatalogArrangement.Now.AddDays(1);

    [Fact]
    public async Task A_valid_ticket_enters_showing_its_type_and_holder_and_its_buyer_sees_it_used()
    {
        var (buyer, @event, order, _, ticket) = await Tickets.PaidTicketAsync(SoonStart);
        await buyer.SetHolderAsync(ticket.Id, "Bruno Lima", "529.982.247-25");
        DoorOpen(@event.Schedule.StartsAt);
        var admin = await AdminAsync();

        var result = await ScanAsync(admin, @event.Id, ticket.QrCode!);

        result.ShouldBe(new CheckInResultBody(true, null, "Pista", "Bruno Lima", Api.Clock.GetUtcNow(), null));
        var used = await CancellationArrangement.TicketAsync(buyer, ticket.Id);
        (used.Status, used.CheckedInAt, used.QrCode).ShouldBe(("CheckedIn", Api.Clock.GetUtcNow(), null));
        (await AdminOrderTimelineTests.OrderAsync(admin, order.Id)).Timeline
            .ShouldContain(new TimelineEntryBody(Api.Clock.GetUtcNow(), "AdminAction", "TicketCheckedIn", "Administradora Bia"));
    }

    [Fact]
    public async Task A_used_ticket_is_refused_with_when_it_was_used()
    {
        var (_, @event, _, _, ticket) = await Tickets.PaidTicketAsync(SoonStart);
        DoorOpen(@event.Schedule.StartsAt);
        var admin = await AdminAsync();
        await ScanAsync(admin, @event.Id, ticket.QrCode!);
        var usedAt = Api.Clock.GetUtcNow();
        Api.Clock.Advance(TimeSpan.FromMinutes(20));

        var again = await ScanAsync(admin, @event.Id, ticket.QrCode!);

        again.ShouldBe(new CheckInResultBody(false, "AlreadyUsed", "Pista", null, usedAt, null));
    }

    [Fact]
    public async Task Two_scans_of_the_same_qr_at_once_let_one_in()
    {
        var (_, @event, _, _, ticket) = await Tickets.PaidTicketAsync(SoonStart);
        DoorOpen(@event.Schedule.StartsAt);
        Browser[] doors = [await AdminAsync(), await AdminAsync()];

        var results = await Task.WhenAll(doors.Select(door => ScanAsync(door, @event.Id, ticket.QrCode!)));

        results.Count(r => r.Accepted).ShouldBe(1);
        results.Single(r => !r.Accepted).Refusal.ShouldBe("AlreadyUsed");
    }

    [Fact]
    public async Task A_ticket_of_another_event_an_unknown_code_and_a_replaced_qr_are_refused()
    {
        var (buyer, @event, _, _, ticket) = await Tickets.PaidTicketAsync(SoonStart);
        var other = await Tickets.Catalog.AddEventAsync("Noite da Maré", startsAt: @event.Schedule.StartsAt);
        DoorOpen(@event.Schedule.StartsAt);
        var admin = await AdminAsync();
        var oldQr = ticket.QrCode!;
        await buyer.RegenerateQrAsync(ticket.Id);

        (await ScanAsync(admin, other.Id, (await CancellationArrangement.TicketAsync(buyer, ticket.Id)).QrCode!)).Refusal
            .ShouldBe("OtherEvent");
        (await ScanAsync(admin, @event.Id, "codigo-que-nao-existe-123")).Refusal.ShouldBe("NotFound");
        (await ScanAsync(admin, @event.Id, oldQr)).Refusal.ShouldBe("NotFound");
    }

    [Fact]
    public async Task A_cancelled_ticket_and_one_waiting_for_its_cancellation_are_refused()
    {
        var (buyer, @event, _, _, first) = await Tickets.PaidTicketAsync(SoonStart, quantity: 2);
        var second = (await buyer.TicketsAsync()).Single(t => t.Id != first.Id);
        var admin = await AdminAsync();
        await CancellationArrangement.CancelDirectlyAsync(admin, first.Id, "Fraude");
        await CancellationArrangement.RequestAsync(buyer, second.Id);
        DoorOpen(@event.Schedule.StartsAt);

        (await ScanAsync(admin, @event.Id, first.QrCode!)).Refusal.ShouldBe("Cancelled");
        (await ScanAsync(admin, @event.Id, second.QrCode!)).Refusal.ShouldBe("CancellationPending");
    }

    [Fact]
    public async Task Before_the_door_opens_it_says_when_and_after_the_end_it_says_it_is_over()
    {
        var (_, @event, _, _, ticket) = await Tickets.PaidTicketAsync(SoonStart);
        var admin = await AdminAsync();
        Api.Clock.Advance(@event.Schedule.StartsAt - TimeSpan.FromHours(4) - Api.Clock.GetUtcNow());

        var early = await ScanAsync(admin, @event.Id, ticket.QrCode!);
        Api.Clock.Advance(@event.Schedule.EndsAt - Api.Clock.GetUtcNow());
        var late = await ScanAsync(admin, @event.Id, ticket.QrCode!);

        early.ShouldBe(new CheckInResultBody(false, "NotOpenYet", "Pista", null, null, @event.Schedule.StartsAt.AddHours(-3)));
        late.Refusal.ShouldBe("EventEnded");
    }

    [Fact]
    public async Task A_blank_code_is_a_bad_request_and_an_unknown_event_is_not_found()
    {
        var admin = await AdminAsync();
        var @event = await Tickets.Catalog.AddEventAsync();

        (await admin.PostAsync("/api/admin/checkin", new { eventId = @event.Id, code = " " })).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
        (await admin.PostAsync("/api/admin/checkin", new { eventId = Guid.CreateVersion7(), code = "abc" })).StatusCode
            .ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_an_administrator_checks_in()
    {
        var (buyer, @event, _, _, ticket) = await Tickets.PaidTicketAsync(SoonStart);
        DoorOpen(@event.Schedule.StartsAt);
        var body = new { eventId = @event.Id, code = ticket.QrCode };

        (await buyer.Browser.PostAsync("/api/admin/checkin", body)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await new Browser(Api.CreateClient()).PostAsync("/api/admin/checkin", body)).StatusCode
            .ShouldBe(HttpStatusCode.Unauthorized);
        (await CancellationArrangement.TicketAsync(buyer, ticket.Id)).Status.ShouldBe("Valid");
    }

    /// <summary>Moves the clock to an hour before the start: the door is open.</summary>
    private void DoorOpen(DateTimeOffset startsAt) => Api.Clock.Advance(startsAt - TimeSpan.FromHours(1) - Api.Clock.GetUtcNow());

    private Task<Browser> AdminAsync() => new AdminArrangement(Api).SignInAsAdminAsync();

    private static async Task<CheckInResultBody> ScanAsync(Browser admin, Guid eventId, string code)
    {
        var response = await admin.PostAsync("/api/admin/checkin", new { eventId, code });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<CheckInResultBody>(TestContext.Current.CancellationToken))!;
    }
}
