using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.IntegrationTests.Catalog;
using TicketGate.Api.IntegrationTests.Infrastructure;

namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>The Administrator creates a draft with its Ticket Types, edits it, uploads the cover and publishes it.</summary>
public sealed class AdminEventTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private static readonly string[] None = [];
    private static readonly AdminTicketTypeBody[] NoTicketTypes = [];

    private AdminArrangement Admin => new(Api);

    [Fact]
    public async Task A_new_event_is_a_draft_with_its_ticket_types_and_defaults()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var form = AdminArrangement.ValidForm() with
        {
            TicketTypes = [new(null, "Pista", 180m, 100), new(null, "VIP", 420.5m, 20)],
        };

        var id = await AdminArrangement.CreateAsync(admin, form);

        var created = await AdminArrangement.GetAsync(admin, id);
        // Records compare lists by reference: the lists are checked on their own, below.
        (created with { MissingForPublication = None, TicketTypes = NoTicketTypes }).ShouldBe(new AdminEventBody(
            id,
            "Festival Aurora",
            "Line-up:\nAna Vitória",
            "Shows",
            "Arena Pacaembu",
            "São Paulo",
            "SP",
            "America/Sao_Paulo",
            new DateTime(2027, 3, 20, 21, 0, 0),
            new DateTime(2027, 3, 20, 23, 0, 0),
            SalesStartAt: null,
            // Sales end when the Event starts, unless the Administrator says otherwise.
            SalesEndAt: new DateTime(2027, 3, 20, 21, 0, 0),
            PurchaseLimit: 6,
            "Draft",
            CoverImageId: null,
            MissingForPublication: None,
            TicketTypes: NoTicketTypes));
        created.MissingForPublication.ShouldBe(["Cover"]);
        created.TicketTypes.Select(t => (t.Name, t.Price, t.Capacity, t.Available))
            .ShouldBe([("Pista", 180m, 100, 100), ("VIP", 420.5m, 20, 20)]);
    }

    [Fact]
    public async Task A_draft_is_listed_for_the_admin_but_not_shown_in_the_catalog()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());

        var catalog = await CatalogAsync();
        var adminList = await admin.Client.GetFromJsonAsync<IReadOnlyList<AdminEventListItemBody>>(
            new Uri("/api/admin/events", UriKind.Relative), TestContext.Current.CancellationToken);

        catalog.ShouldBeEmpty();
        adminList!.Select(e => (e.Id, e.Status)).ShouldBe([(id, "Draft")]);
    }

    [Fact]
    public async Task Publishing_shows_the_event_in_the_catalog_with_its_times_in_utc_and_its_cover()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var form = AdminArrangement.ValidForm() with
        {
            TimeZone = "America/Manaus",
            City = "Manaus",
            State = "AM",
            SalesEndAt = new DateTime(2027, 3, 20, 22, 0, 0),
        };
        var id = await AdminArrangement.CreateAsync(admin, form);
        (await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png())).StatusCode
            .ShouldBe(HttpStatusCode.NoContent);

        var publish = await admin.PostAsync($"/api/admin/events/{id}/publish");

        publish.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var listed = (await CatalogAsync()).ShouldHaveSingleItem();
        listed.Id.ShouldBe(id);
        // 21:00 in Manaus (UTC-4) is 01:00 UTC the next day.
        listed.StartsAt.ShouldBe(new DateTimeOffset(2027, 3, 21, 1, 0, 0, TimeSpan.Zero));
        listed.EndsAt.ShouldBe(new DateTimeOffset(2027, 3, 21, 3, 0, 0, TimeSpan.Zero));
        listed.CoverImageId.ShouldBe((await AdminArrangement.GetAsync(admin, id)).CoverImageId);
        listed.CoverImageId.ShouldNotBeNull();
        (await AdminArrangement.GetAsync(admin, id)).Status.ShouldBe("Published");
    }

    [Fact]
    public async Task Publishing_an_incomplete_event_explains_what_is_missing()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm() with { TicketTypes = [] });

        var publish = await admin.PostAsync($"/api/admin/events/{id}/publish");

        publish.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var problem = await publish.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        problem!.Title.ShouldBe("Para publicar, falta: ao menos um Tipo de Ingresso e a imagem de capa.");
        (await CatalogAsync()).ShouldBeEmpty();
        (await AdminArrangement.GetAsync(admin, id)).MissingForPublication.ShouldBe(["TicketType", "Cover"]);
    }

    [Fact]
    public async Task Editing_replaces_the_details_and_updates_adds_and_removes_ticket_types()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm() with
        {
            TicketTypes = [new(null, "Pista", 180m, 100), new(null, "Camarote", 600m, 10)],
        });
        var pista = (await AdminArrangement.GetAsync(admin, id)).TicketTypes.Single(t => t.Name == "Pista");

        var update = await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with
        {
            Name = "Festival Aurora 2027",
            Category = "TheaterAndComedy",
            EndsAt = new DateTime(2027, 3, 21, 2, 0, 0),
            SalesEndAt = new DateTime(2027, 3, 21, 1, 0, 0),
            PurchaseLimit = 4,
            TicketTypes = [new(pista.Id, "Pista Premium", 200m, 150), new(null, "Meia", 90m, 50)],
        });

        update.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var edited = await AdminArrangement.GetAsync(admin, id);
        edited.Name.ShouldBe("Festival Aurora 2027");
        edited.Category.ShouldBe("TheaterAndComedy");
        edited.EndsAt.ShouldBe(new DateTime(2027, 3, 21, 2, 0, 0));
        edited.SalesEndAt.ShouldBe(new DateTime(2027, 3, 21, 1, 0, 0));
        edited.PurchaseLimit.ShouldBe(4);
        edited.TicketTypes.Select(t => (t.Id == pista.Id, t.Name, t.Price, t.Capacity, t.Available))
            .ShouldBe([(true, "Pista Premium", 200m, 150, 150), (false, "Meia", 90m, 50, 50)], ignoreOrder: true);
    }

    [Fact]
    public async Task Every_change_is_recorded_with_who_and_when()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with { Name = "Outro nome" });
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png());
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        await admin.PostAsync($"/api/admin/events/{id}/publish");

        var history = await AdminArrangement.HistoryAsync(admin, id);

        var start = TicketGateApiFactory.InitialTime;
        history.Select(h => (h.At, h.Action, h.ActorName)).ShouldBe([
            (start, "EventCreated", "Administradora Bia"),
            (start.AddMinutes(5), "EventUpdated", "Administradora Bia"),
            (start.AddMinutes(10), "EventCoverChanged", "Administradora Bia"),
            (start.AddMinutes(15), "EventPublished", "Administradora Bia"),
        ]);
    }

    [Theory]
    [InlineData("EndsAt")]
    [InlineData("SalesEndAt")]
    [InlineData("SalesStartAt")]
    [InlineData("TimeZone")]
    [InlineData("State")]
    [InlineData("TicketTypes[0].Price")]
    public async Task An_incoherent_form_is_a_validation_problem_on_the_field_at_fault(string field)
    {
        var admin = await Admin.SignInAsAdminAsync();
        var valid = AdminArrangement.ValidForm();
        var form = field switch
        {
            "EndsAt" => valid with { EndsAt = valid.StartsAt },
            "SalesEndAt" => valid with { SalesEndAt = valid.EndsAt.AddMinutes(1) },
            "SalesStartAt" => valid with { SalesStartAt = valid.StartsAt },
            "TimeZone" => valid with { TimeZone = "Europe/Lisbon" },
            "State" => valid with { State = "XX" },
            _ => valid with { TicketTypes = [new(null, "Pista", 10.005m, 10)] },
        };

        var response = await admin.PostAsync("/api/admin/events", form);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken);
        problem!.Errors.Keys.ShouldContain(field);
        (await admin.Client.GetFromJsonAsync<IReadOnlyList<AdminEventListItemBody>>(
            new Uri("/api/admin/events", UriKind.Relative), TestContext.Current.CancellationToken))!.ShouldBeEmpty();
    }

    [Fact]
    public async Task Editing_an_unknown_event_is_not_found()
    {
        var admin = await Admin.SignInAsAdminAsync();

        var response = await admin.PutAsync($"/api/admin/events/{Guid.CreateVersion7()}", AdminArrangement.ValidForm());

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_published_event_cannot_be_left_without_ticket_types()
    {
        var admin = await Admin.SignInAsAdminAsync();
        var id = await AdminArrangement.CreateAsync(admin, AdminArrangement.ValidForm());
        await AdminArrangement.UploadCoverAsync(admin, id, AdminArrangement.Png());
        await admin.PostAsync($"/api/admin/events/{id}/publish");

        var response = await admin.PutAsync($"/api/admin/events/{id}", AdminArrangement.ValidForm() with { TicketTypes = [] });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await AdminArrangement.GetAsync(admin, id)).TicketTypes.ShouldHaveSingleItem();
    }

    private async Task<IReadOnlyList<EventSummaryBody>> CatalogAsync() =>
        (await Api.CreateClient().GetFromJsonAsync<IReadOnlyList<EventSummaryBody>>(
            new Uri("/api/events", UriKind.Relative), TestContext.Current.CancellationToken))!;
}

public sealed record AdminEventListItemBody(Guid Id, string Name, string Status);
