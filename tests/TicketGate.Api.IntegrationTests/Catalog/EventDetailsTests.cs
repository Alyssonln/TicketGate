using System.Net;
using System.Net.Http.Json;
using TicketGate.Api.IntegrationTests.Infrastructure;
using TicketGate.Domain.Events;

namespace TicketGate.Api.IntegrationTests.Catalog;

public sealed class EventDetailsTests(PostgresApi fixture) : PostgresApiTest(fixture)
{
    private static readonly DateTimeOffset Now = CatalogArrangement.Now;
    private static readonly TicketTypeBody[] NoTicketTypes = [];

    private CatalogArrangement Catalog => new(Api);

    [Fact]
    public async Task Shows_a_published_event_with_its_ticket_types_cheapest_first()
    {
        var startsAt = Now.AddDays(30);
        var @event = await Catalog.AddEventAsync(
            "Festival Aurora",
            description: "Line-up:\nAna Vitória",
            category: EventCategory.Shows,
            startsAt: startsAt,
            purchaseLimit: 4,
            ticketTypes: [("VIP", 420m, 10), ("Meia", 90m, 50), ("Pista", 180m, 100)]);
        await Catalog.SetAvailableAsync(@event.TicketTypes[0], 3);
        await Catalog.SetAvailableAsync(@event.TicketTypes[1], 0);

        var details = await GetAsync(@event.Id);

        (details with { TicketTypes = NoTicketTypes }).ShouldBe(new EventDetailsBody(
            @event.Id,
            "Festival Aurora",
            "Line-up:\nAna Vitória",
            "Shows",
            "Arena Pacaembu",
            "São Paulo",
            "SP",
            "America/Sao_Paulo",
            startsAt,
            startsAt.AddHours(4),
            null,
            "Open",
            4,
            NoTicketTypes,
            @event.CoverImageId));
        details.TicketTypes.ShouldBe([
            new TicketTypeBody(@event.TicketTypes[1].Id, "Meia", 90m, 0),
            new TicketTypeBody(@event.TicketTypes[2].Id, "Pista", 180m, 100),
            new TicketTypeBody(@event.TicketTypes[0].Id, "VIP", 420m, 3),
        ]);
    }

    [Fact]
    public async Task An_event_that_already_happened_can_still_be_opened()
    {
        var @event = await Catalog.AddEventAsync("Já passou", startsAt: Now.AddDays(-3));

        var details = await GetAsync(@event.Id);

        details.SalesStatus.ShouldBe("Closed");
    }

    [Fact]
    public async Task A_draft_is_not_found()
    {
        var draft = await Catalog.AddEventAsync("Rascunho", published: false);

        await ShouldBeNotFoundAsync($"/api/events/{draft.Id}");
    }

    [Fact]
    public async Task An_unknown_event_is_not_found()
    {
        await ShouldBeNotFoundAsync($"/api/events/{Guid.CreateVersion7()}");
    }

    private async Task ShouldBeNotFoundAsync(string url)
    {
        var response = await Api.CreateClient().GetAsync(
            new Uri(url, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    private async Task<EventDetailsBody> GetAsync(Guid id) =>
        (await Api.CreateClient().GetFromJsonAsync<EventDetailsBody>(
            new Uri($"/api/events/{id}", UriKind.Relative), TestContext.Current.CancellationToken))!;
}
