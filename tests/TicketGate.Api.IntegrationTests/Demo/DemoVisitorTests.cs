using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Admin;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;

namespace TicketGate.Api.IntegrationTests.Demo;

/// <summary>
/// With DemoMode, a recruiter tries the platform in one click: as a Visitante of their own, who already has a history
/// in every state and reads their e-mails in the app, or as the demo's Administrator. Without it, none of this exists.
/// </summary>
public sealed class DemoVisitorTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private DemoArrangement Demo => new(Api);

    [Fact]
    public async Task Trying_as_a_buyer_signs_in_a_new_visitor_with_history_in_every_state()
    {
        await Demo.SeedWithAdminAsync();
        var visitor = Demo.NewBrowser();

        var response = await visitor.PostAsync("/api/account/demo/visitor");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var me = await DemoArrangement.ReadAsync<MeBody>(await visitor.GetAsync("/api/me"));
        me.Roles.ShouldBe(["Buyer"]);
        me.Name.ShouldStartWith("Visitante");

        var tickets = await DemoArrangement.ReadAsync<IReadOnlyList<TicketBody>>(await visitor.GetAsync("/api/tickets"));
        tickets.ShouldContain(t => t.Status == "Valid" && t.HolderName != null);
        tickets.ShouldContain(t => t.Status == "Valid" && t.HolderName == null);
        tickets.ShouldContain(t => t.Status == "CheckedIn" && t.EventStartsAt < Api.Clock.GetUtcNow());
        tickets.ShouldContain(t => t.Status == "CancellationRequested" && t.Cancellation!.Status == "Pending");
        tickets.ShouldContain(t => t.Status == "Cancelled" && t.Refund!.Status == "Completed");

        var inbox = await DemoArrangement.InboxAsync(visitor);
        inbox.Select(e => e.Kind).Distinct().Order().ShouldBe(
            ["CancellationDecided", "OrderExpired", "OrderPaid", "OrderPlaced", "RefundCompleted"]);
        inbox.ShouldAllBe(e => e.To == me.Email && e.Html.Contains("meus-ingressos", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Each_visitor_sees_only_their_own_tickets_and_emails()
    {
        await Demo.SeedWithAdminAsync();
        var ana = Demo.NewBrowser();
        var bruno = Demo.NewBrowser();
        (await ana.PostAsync("/api/account/demo/visitor")).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await bruno.PostAsync("/api/account/demo/visitor")).StatusCode.ShouldBe(HttpStatusCode.Created);

        var anaTickets = await DemoArrangement.ReadAsync<IReadOnlyList<TicketBody>>(await ana.GetAsync("/api/tickets"));
        var brunoTickets = await DemoArrangement.ReadAsync<IReadOnlyList<TicketBody>>(await bruno.GetAsync("/api/tickets"));

        anaTickets.Select(t => t.Id).ShouldNotContain(id => brunoTickets.Any(b => b.Id == id));
        var anaInbox = await DemoArrangement.InboxAsync(ana);
        var brunoInbox = await DemoArrangement.InboxAsync(bruno);
        anaInbox.Select(e => e.Id).ShouldNotContain(id => brunoInbox.Any(b => b.Id == id));
        anaInbox.Select(e => e.To).Distinct().ShouldHaveSingleItem().ShouldNotBe(brunoInbox[0].To);
    }

    [Fact]
    public async Task Visitors_never_take_the_last_tickets_of_an_event_that_is_almost_sold_out()
    {
        await Demo.SeedWithAdminAsync();
        var before = await DemoArrangement.ReadAsync<IReadOnlyList<EventSummaryBody>>(await Demo.NewBrowser().GetAsync("/api/events"));
        var almostSoldOut = before.Where(e => e.AvailableTickets is > 0 and <= 5).ToDictionary(e => e.Id, e => e.AvailableTickets);

        for (var i = 0; i < 3; i++)
        {
            (await Demo.NewBrowser().PostAsync("/api/account/demo/visitor")).StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        var after = await DemoArrangement.ReadAsync<IReadOnlyList<EventSummaryBody>>(await Demo.NewBrowser().GetAsync("/api/events"));
        almostSoldOut.ShouldNotBeEmpty();
        foreach (var (id, available) in almostSoldOut)
        {
            after.Single(e => e.Id == id).AvailableTickets.ShouldBe(available);
        }
    }

    [Fact]
    public async Task Entering_as_administrator_signs_in_the_demo_administrator()
    {
        await Demo.SeedWithAdminAsync();
        var recruiter = Demo.NewBrowser();

        (await recruiter.PostAsync("/api/account/demo/admin")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var me = await DemoArrangement.ReadAsync<MeBody>(await recruiter.GetAsync("/api/me"));
        me.Email.ShouldBe(AdminArrangement.AdminEmail);
        me.Roles.ShouldContain("Admin");
        (await recruiter.GetAsync("/api/admin/events")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_inbox_shows_a_buyer_the_emails_queued_for_them_and_nobody_else()
    {
        Api.DemoMode = true;
        var @event = await new CatalogArrangement(Api).AddEventAsync(ticketTypes: [("Pista", 180m, 100)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var bruno = await BuyerSession.SignUpAsync(Api, "bruno@example.com");
        var order = await ana.PlacedAsync(@event, 2);

        var anaInbox = await DemoArrangement.InboxAsync(ana.Browser);

        var placed = anaInbox.ShouldHaveSingleItem();
        placed.Kind.ShouldBe("OrderPlaced");
        placed.Subject.ShouldContain(order.Code);
        placed.Html.ShouldContain(order.Code);
        (await DemoArrangement.InboxAsync(bruno.Browser)).ShouldBeEmpty();
        (await Api.CreateClient().GetAsync(new Uri("/api/demo/emails", UriKind.Relative), TestContext.Current.CancellationToken))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Without_demo_mode_there_is_no_one_click_entry_nor_inbox()
    {
        await Demo.SeedWithAdminAsync();
        Api.DemoMode = false;
        var recruiter = Demo.NewBrowser();
        var buyer = await BuyerSession.SignUpAsync(Api);

        (await recruiter.PostAsync("/api/account/demo/visitor")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await recruiter.PostAsync("/api/account/demo/admin")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await buyer.Browser.GetAsync("/api/demo/emails")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await DemoArrangement.ReadAsync<DemoSettingsBody>(await recruiter.GetAsync("/api/demo"))).Enabled.ShouldBeFalse();
    }

    [Fact]
    public async Task With_demo_mode_the_spa_learns_where_the_fake_bank_is()
    {
        Api.DemoMode = true;

        var settings = await DemoArrangement.ReadAsync<DemoSettingsBody>(await Demo.NewBrowser().GetAsync("/api/demo"));

        settings.ShouldBe(new DemoSettingsBody(true, new Uri(TicketGateApiFactory.FakeBankUrl)));
    }
}
