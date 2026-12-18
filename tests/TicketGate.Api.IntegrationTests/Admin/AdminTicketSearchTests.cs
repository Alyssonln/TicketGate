using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Api.IntegrationTests.Payments;

namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>At the door, the Administrator finds Tickets by the Order's code or by the Buyer's e-mail.</summary>
public sealed class AdminTicketSearchTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private CatalogArrangement Catalog => new(Api);
    private PixWebhooks Pix => new(Api);

    [Fact]
    public async Task By_the_orders_code_ignoring_case_with_the_holder_and_the_cpf_masked()
    {
        var @event = await Catalog.AddEventAsync("Festival Aurora", ticketTypes: [("Pista", 180m, 100)]);
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var order = await ana.PlacedAsync(@event, 2);
        await Pix.PayAsync(order);
        var tickets = await ana.TicketsAsync();
        await ana.SetHolderAsync(tickets[0].Id, "Bruno Lima", "529.982.247-25");
        await Pix.PayAsync(await (await BuyerSession.SignUpAsync(Api, "carla@example.com")).PlacedAsync(@event, 1));

        var found = await SearchAsync(await AdminAsync(), order.Code.ToLowerInvariant());

        found.Count.ShouldBe(2);
        found.ShouldAllBe(t => t.OrderId == order.Id && t.OrderCode == order.Code && t.EventName == "Festival Aurora"
            && t.TicketTypeName == "Pista" && t.Status == "Valid" && t.BuyerEmail == "ana@example.com");
        found.Single(t => t.Id == tickets[0].Id).ShouldSatisfyAllConditions(
            t => t.HolderName.ShouldBe("Bruno Lima"),
            t => t.HolderCpf.ShouldBe("***.982.247-**"));
    }

    [Fact]
    public async Task By_the_buyers_email_ignoring_case_across_their_orders()
    {
        var aurora = await Catalog.AddEventAsync("Festival Aurora");
        var maré = await Catalog.AddEventAsync("Noite da Maré");
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        await Pix.PayAsync(await ana.PlacedAsync(aurora, 1));
        await Pix.PayAsync(await ana.PlacedAsync(maré, 2));
        await Pix.PayAsync(await (await BuyerSession.SignUpAsync(Api, "carla@example.com")).PlacedAsync(aurora, 1));

        var found = await SearchAsync(await AdminAsync(), "  Ana@Example.com ");

        found.Count.ShouldBe(3);
        found.ShouldAllBe(t => t.BuyerEmail == "ana@example.com");
    }

    [Fact]
    public async Task Nothing_found_is_an_empty_list()
    {
        (await SearchAsync(await AdminAsync(), "TG-ZZZZZZ")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_blank_search_is_a_bad_request()
    {
        (await (await AdminAsync()).GetAsync("/api/admin/tickets?search=%20")).StatusCode
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    private Task<Browser> AdminAsync() => new AdminArrangement(Api).SignInAsAdminAsync();

    private static async Task<IReadOnlyList<AdminTicketBody>> SearchAsync(Browser admin, string search)
    {
        var response = await admin.GetAsync($"/api/admin/tickets?search={Uri.EscapeDataString(search)}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<IReadOnlyList<AdminTicketBody>>(
            TestContext.Current.CancellationToken))!;
    }
}
