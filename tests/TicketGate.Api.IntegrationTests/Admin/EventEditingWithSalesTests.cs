using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Accounts;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Api.IntegrationTests.Orders;
using TicketGate.Api.IntegrationTests.Payments;

namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>
/// The Administrator adjusts an Event already on sale without breaking what Buyers bought: date, time, time zone and
/// venue lock after the first paid Order; a new price is only for new Orders; capacity moves by an atomic delta and
/// never below what is sold or reserved; Ticket Types with Orders stay; an Event with Orders stays published.
/// </summary>
public sealed class EventEditingWithSalesTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private AdminArrangement Admin => new(Api);
    private PixWebhooks Pix => new(Api);

    [Fact]
    public async Task After_the_first_paid_order_date_time_time_zone_and_venue_are_locked()
    {
        var (admin, id, pista) = await OnSaleAsync();
        await Pix.PayAsync(await PlaceAsync(id, pista, 1));

        foreach (var form in new[]
        {
            AdminArrangement.ValidForm() with { StartsAt = new DateTime(2027, 3, 20, 20, 0, 0) },
            AdminArrangement.ValidForm() with { EndsAt = new DateTime(2027, 3, 21, 1, 0, 0) },
            AdminArrangement.ValidForm() with { TimeZone = "America/Bahia" },
            AdminArrangement.ValidForm() with { Venue = "Allianz Parque" },
            AdminArrangement.ValidForm() with { City = "Campinas" },
        })
        {
            var response = await admin.PutAsync($"/api/admin/events/{id}", form with { TicketTypes = [Same(pista)] });

            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            var problem = await ProblemAsync(response);
            problem.Code.ShouldBe("EventScheduleLocked");
            problem.Title.ShouldBe(
                "Data, horário, fuso e local não podem mais mudar: o evento já tem pedidos pagos.");
        }

        var kept = await AdminArrangement.GetAsync(admin, id);
        (kept.StartsAt, kept.EndsAt, kept.TimeZone, kept.Venue, kept.City)
            .ShouldBe((new DateTime(2027, 3, 20, 21, 0, 0), new DateTime(2027, 3, 20, 23, 0, 0), "America/Sao_Paulo", "Arena Pacaembu", "São Paulo"));
    }

    [Fact]
    public async Task What_buyers_did_not_pay_for_by_date_or_place_still_changes_after_sales()
    {
        var (admin, id, pista) = await OnSaleAsync();
        await Pix.PayAsync(await PlaceAsync(id, pista, 1));

        var response = await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with
        {
            Name = "Festival Aurora 2027",
            Description = "Line-up completo",
            SalesEndAt = new DateTime(2027, 3, 20, 22, 0, 0),
            PurchaseLimit = 4,
            TicketTypes = [Same(pista) with { Name = "Pista Premium" }],
        });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var edited = await AdminArrangement.GetAsync(admin, id);
        (edited.Name, edited.SalesEndAt, edited.PurchaseLimit, edited.TicketTypes.Single().Name)
            .ShouldBe(("Festival Aurora 2027", new DateTime(2027, 3, 20, 22, 0, 0), 4, "Pista Premium"));
    }

    [Fact]
    public async Task An_order_awaiting_payment_does_not_lock_the_date()
    {
        var (admin, id, pista) = await OnSaleAsync();
        await PlaceAsync(id, pista, 1);

        var response = await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with
        {
            StartsAt = new DateTime(2027, 3, 20, 20, 0, 0),
            TicketTypes = [Same(pista)],
        });

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_new_price_is_for_new_orders_only()
    {
        var (admin, id, pista) = await OnSaleAsync();
        var ana = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var before = await BuyerSession.ReadAsync(await ana.PlaceAsync(Body(id, pista, 2)));
        await Pix.PayAsync(before);

        (await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with
        {
            TicketTypes = [Same(pista) with { Price = 200m }],
        })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var after = await PlaceAsync(id, pista, 2, "bruno@example.com");

        after.Total.ShouldBe(400m);
        after.Items.Single().UnitPrice.ShouldBe(200m);
        var paidBefore = await BuyerSession.ReadAsync(await ana.GetAsync(before.Id));
        (paidBefore.Total, paidBefore.Items.Single().UnitPrice).ShouldBe((360m, 180m));
    }

    [Fact]
    public async Task Capacity_moves_by_a_delta_that_keeps_what_is_sold_and_reserved()
    {
        var (admin, id, pista) = await OnSaleAsync();
        await Pix.PayAsync(await PlaceAsync(id, pista, 2));
        await PlaceAsync(id, pista, 3, "bruno@example.com");

        (await ResizeAsync(admin, id, pista, 120)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AdminArrangement.GetAsync(admin, id)).TicketTypes.Single().ShouldSatisfyAllConditions(
            t => t.Capacity.ShouldBe(120),
            t => t.Available.ShouldBe(115));

        (await ResizeAsync(admin, id, pista, 5)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AdminArrangement.GetAsync(admin, id)).TicketTypes.Single().Available.ShouldBe(0);
    }

    [Fact]
    public async Task Capacity_cannot_drop_below_what_is_sold_and_reserved()
    {
        var (admin, id, pista) = await OnSaleAsync();
        await Pix.PayAsync(await PlaceAsync(id, pista, 2));
        await PlaceAsync(id, pista, 3, "bruno@example.com");

        var response = await ResizeAsync(admin, id, pista, 4);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = (await response.Content.ReadFromJsonAsync<ValidationBody>(TestContext.Current.CancellationToken))!.Errors;
        errors["TicketTypes[0].Capacity"].ShouldBe(["A capacidade não pode ficar abaixo dos 5 ingressos já vendidos ou reservados."]);
        (await AdminArrangement.GetAsync(admin, id)).TicketTypes.Single()
            .ShouldSatisfyAllConditions(t => t.Capacity.ShouldBe(100), t => t.Available.ShouldBe(95));
    }

    [Fact]
    public async Task Resizing_while_buyers_order_loses_none_of_their_units()
    {
        var (admin, id, pista) = await OnSaleAsync();
        var buyers = new List<BuyerSession>();
        for (var i = 0; i < 12; i++)
        {
            buyers.Add(await BuyerSession.SignUpAsync(Api, $"comprador{i}@example.com"));
        }

        var orders = buyers.Select(b => b.PlaceAsync(Body(id, pista, 1))).ToList();
        var resizes = Enumerable.Range(1, 4).Select(i => ResizeAsync(admin, id, pista, 100 + i)).ToList();
        await Task.WhenAll([.. orders, .. resizes]);

        var placed = (await Task.WhenAll(orders)).Count(r => r.StatusCode == HttpStatusCode.Created);
        var ticketType = (await AdminArrangement.GetAsync(admin, id)).TicketTypes.Single();
        (ticketType.Capacity - ticketType.Available).ShouldBe(placed);
    }

    [Fact]
    public async Task Ticket_types_are_added_any_time_and_removed_only_without_orders()
    {
        var (admin, id, pista) = await OnSaleAsync();
        await PlaceAsync(id, pista, 1);

        var added = await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with
        {
            TicketTypes = [Same(pista), new TicketTypeFormBody(null, "VIP", 400m, 10)],
        });
        added.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var vip = (await AdminArrangement.GetAsync(admin, id)).TicketTypes.Single(t => t.Name == "VIP");

        var withoutPista = await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with
        {
            TicketTypes = [Same(vip)],
        });
        withoutPista.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await ProblemAsync(withoutPista);
        problem.Code.ShouldBe("TicketTypeHasOrders");
        problem.Title.ShouldBe("O tipo de ingresso “Pista” já tem pedidos e não pode ser removido.");

        var withoutVip = await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with
        {
            TicketTypes = [Same(pista)],
        });
        withoutVip.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AdminArrangement.GetAsync(admin, id)).TicketTypes.ShouldHaveSingleItem().Name.ShouldBe("Pista");
    }

    [Fact]
    public async Task Unpublishing_takes_an_event_without_orders_off_the_catalog()
    {
        var (admin, id, _) = await OnSaleAsync();

        var response = await admin.PostAsync($"/api/admin/events/{id}/unpublish");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await AdminArrangement.GetAsync(admin, id)).Status.ShouldBe("Draft");
        (await Api.CreateClient().GetAsync(new Uri($"/api/events/{id}", UriKind.Relative), TestContext.Current.CancellationToken))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await AdminArrangement.HistoryAsync(admin, id)).Select(h => h.Action).ShouldContain("EventUnpublished");
    }

    [Fact]
    public async Task An_event_with_orders_stays_published_even_if_they_all_ended()
    {
        var (admin, id, pista) = await OnSaleAsync();
        var buyer = await BuyerSession.SignUpAsync(Api, "ana@example.com");
        var order = await BuyerSession.ReadAsync(await buyer.PlaceAsync(Body(id, pista, 1)));
        await buyer.CancelAsync(order.Id);

        var response = await admin.PostAsync($"/api/admin/events/{id}/unpublish");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ProblemAsync(response)).Code.ShouldBe("EventHasOrders");
        (await AdminArrangement.GetAsync(admin, id)).Status.ShouldBe("Published");
    }

    [Fact]
    public async Task Each_change_is_audited_with_what_changed()
    {
        var (admin, id, pista) = await OnSaleAsync();
        Api.Clock.Advance(TimeSpan.FromMinutes(1));

        await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with
        {
            TicketTypes = [Same(pista) with { Price = 200m, Capacity = 120 }],
        });

        var updated = (await AdminArrangement.HistoryAsync(admin, id))[^1];
        updated.Action.ShouldBe("EventUpdated");
        updated.Detail.ShouldBe("Pista: preço R$ 180,00 → R$ 200,00; capacidade 100 → 120");
        updated.At.ShouldBe(Api.Clock.GetUtcNow());
    }

    /// <summary>The valid form's Event (Pista, R$ 180, 100 units), published by the Administrator.</summary>
    private async Task<(Browser Admin, Guid Id, AdminTicketTypeBody Pista)> OnSaleAsync()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());
        (await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png())).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await admin.PostAsync($"/api/admin/events/{id}/publish")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        return (admin, id, (await AdminArrangement.GetAsync(admin, id)).TicketTypes.Single());
    }

    private async Task<OrderBody> PlaceAsync(Guid eventId, AdminTicketTypeBody ticketType, int quantity, string email = "ana@example.com")
    {
        var buyer = await BuyerSession.SignUpAsync(Api, email);
        var response = await buyer.PlaceAsync(Body(eventId, ticketType, quantity));
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await BuyerSession.ReadAsync(response);
    }

    private static PlaceOrderBody Body(Guid eventId, AdminTicketTypeBody ticketType, int quantity) =>
        new(eventId, [new PlaceOrderItemBody(ticketType.Id, quantity)]);

    private static TicketTypeFormBody Same(AdminTicketTypeBody t) => new(t.Id, t.Name, t.Price, t.Capacity);

    private static Task<HttpResponseMessage> ResizeAsync(Browser admin, Guid id, AdminTicketTypeBody t, int capacity) =>
        admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with { TicketTypes = [Same(t) with { Capacity = capacity }] });

    private static async Task<ProblemBody> ProblemAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemBody>(TestContext.Current.CancellationToken))!;

    private sealed record ProblemBody(int Status, string Title, string? Code);

    private sealed record ValidationBody(IDictionary<string, string[]> Errors);
}
