using System.Net;
using System.Net.Http.Json;
using TicketGate.EndToEndTests.Infrastructure;

namespace TicketGate.EndToEndTests;

/// <summary>
/// The Fake Bank's chaos mode against the real platform: whatever the gateway throws at it, the outcome is right.
/// A duplicated webhook issues the Tickets once; a Pix after the Charge expired is given back in full.
/// </summary>
[Collection(nameof(UsesApp))]
public sealed class ChaosModeEndToEndTests(TicketGateApp app)
{
    /// <summary>The development Administrator the AppHost seeds (its default credentials).</summary>
    private const string AdminEmail = "admin@ticketgate.local";
    private const string AdminPassword = "admin-ticketgate";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task A_duplicated_webhook_issues_the_tickets_once()
    {
        using var buyer = await SignedUpBuyerAsync();
        var order = await PlaceOrderAsync(buyer, quantity: 2);
        using var bank = app.FakeBank();

        await bank.PayAsync(order.Id, new ChaosBody(Duplicado: true));

        using var admin = app.Browser();
        await admin.LogInAsync(AdminEmail, AdminPassword);
        var adminView = await EventuallyAsync(
            () => admin.GetAsync<AdminOrderBody>($"/api/admin/orders/{order.Id}"),
            o => o.Timeline.Any(e => e.Kind == "DuplicatePixIgnored"),
            "the duplicated webhook to reach the platform");
        adminView.Status.ShouldBe("Paid");
        adminView.Timeline.Count(e => e.Kind == "PixReceived").ShouldBe(1);
        adminView.Timeline.Count(e => e.Kind == "TicketsIssued").ShouldBe(1);

        var tickets = await buyer.GetAsync<IReadOnlyList<TicketBody>>("/api/tickets");
        tickets.Count(t => t.OrderCode == order.Code).ShouldBe(2);
    }

    [Fact]
    public async Task A_pix_after_the_charge_expired_is_given_back_in_full()
    {
        using var buyer = await SignedUpBuyerAsync();
        var order = await PlaceOrderAsync(buyer, quantity: 1);
        using var bank = app.FakeBank();

        // Past the Charge's expiry (and the Reservation's: no margin here), plus a second of slack.
        var wait = order.ExpiresAt - DateTimeOffset.UtcNow + TimeSpan.FromSeconds(1);
        wait.ShouldBeLessThanOrEqualTo(TicketGateApp.ChargeLifetime + TimeSpan.FromSeconds(1));
        await Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, TestContext.Current.CancellationToken);
        await bank.PayAsync(order.Id, new ChaosBody(AposExpiracao: true));

        var refunded = await EventuallyAsync(
            () => buyer.GetAsync<OrderBody>($"/api/orders/{order.Id}"),
            o => o.Refund is { Status: "Completed" },
            "the late Pix to be given back");
        refunded.Status.ShouldBe("Expired");
        refunded.Refund!.Amount.ShouldBe(order.Total);
        (await buyer.GetAsync<IReadOnlyList<TicketBody>>("/api/tickets")).ShouldNotContain(t => t.OrderCode == order.Code);
    }

    private async Task<PlatformBrowser> SignedUpBuyerAsync()
    {
        var buyer = app.Browser();
        await buyer.SignUpAsync("Ana Souza", $"ana-{Guid.NewGuid():N}@example.com", "senha-segura");
        return buyer;
    }

    /// <summary>Orders Tickets of the cheapest Ticket Type with stock, in one of the seeded Events on sale.</summary>
    private static async Task<OrderBody> PlaceOrderAsync(PlatformBrowser buyer, int quantity)
    {
        var events = await buyer.GetAsync<IReadOnlyList<EventSummaryBody>>("/api/events");
        foreach (var summary in events.Where(e => e.SalesStatus == "Open"))
        {
            var @event = await buyer.GetAsync<EventBody>($"/api/events/{summary.Id}");
            if (@event.PurchaseLimit < quantity || @event.TicketTypes.FirstOrDefault(t => t.Available >= quantity) is not { } type)
            {
                continue;
            }

            var response = await buyer.PostAsync(
                "/api/orders",
                new { eventId = @event.Id, items = new[] { new { ticketTypeId = type.Id, quantity } } },
                new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
            response.StatusCode.ShouldBe(
                HttpStatusCode.Created, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            return (await response.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken))!;
        }

        throw new InvalidOperationException("The seed has no Event on sale with stock for this Order.");
    }

    /// <summary>
    /// Asks again (the platform hears of the Pix asynchronously) until the answer is <paramref name="done"/>; fails
    /// saying what it was <paramref name="waitingFor"/> if that takes longer than <see cref="Patience"/>.
    /// </summary>
    private static async Task<T> EventuallyAsync<T>(Func<Task<T>> ask, Func<T, bool> done, string waitingFor)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (true)
        {
            var answer = await ask();
            if (done(answer))
            {
                return answer;
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new TimeoutException($"Waited {Patience.TotalSeconds} s for {waitingFor}; last answer: {answer}");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        }
    }

    // The JSON contracts read here, as far as these tests need them.

    private sealed record EventSummaryBody(Guid Id, string SalesStatus);

    private sealed record EventBody(Guid Id, int PurchaseLimit, IReadOnlyList<TicketTypeBody> TicketTypes);

    private sealed record TicketTypeBody(Guid Id, decimal Price, int Available);

    private sealed record OrderBody(Guid Id, string Code, string Status, decimal Total, DateTimeOffset ExpiresAt, RefundBody? Refund);

    private sealed record RefundBody(decimal Amount, string Status);

    private sealed record TicketBody(Guid Id, string OrderCode, string Status);

    private sealed record AdminOrderBody(string Status, IReadOnlyList<TimelineEntryBody> Timeline);

    private sealed record TimelineEntryBody(DateTimeOffset At, string Kind);
}
