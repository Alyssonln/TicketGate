using Microsoft.AspNetCore.Mvc;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Catalog;
using TicketGate.Domain.Events;

namespace TicketGate.Api.Catalog;

/// <summary>The public catalog: published Events a Buyer can browse without an account.</summary>
[ApiController]
[Route("api/events")]
public sealed class EventsController(
    IQueryHandler<ListEventsQuery, IReadOnlyList<EventSummary>> listEvents,
    IQueryHandler<ListTrendingEventsQuery, IReadOnlyList<EventSummary>> listTrending,
    IQueryHandler<ListCatalogCitiesQuery, IReadOnlyList<string>> listCities,
    IQueryHandler<GetEventDetailsQuery, EventDetails?> getEventDetails) : ControllerBase
{
    /// <summary>Lists published Events that have not ended, soonest first.</summary>
    /// <param name="search">Matches the name, artists (description), venue or city; case and accents are ignored.</param>
    /// <param name="category">Only Events of this category.</param>
    /// <param name="city">Only Events in this city.</param>
    /// <param name="from">Only Events starting on or after this date, at the venue.</param>
    /// <param name="to">Only Events starting on or before this date, at the venue.</param>
    /// <param name="cancellationToken">Aborts the query when the client goes away.</param>
    [HttpGet(Name = "ListEvents")]
    [ProducesResponseType<IReadOnlyList<EventSummary>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IReadOnlyList<EventSummary>> List(
        [FromQuery] string? search,
        [FromQuery] EventCategory? category,
        [FromQuery] string? city,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken) =>
        await listEvents.HandleAsync(
            new ListEventsQuery(new CatalogFilter(search, category, city, from, to)), cancellationToken);

    /// <summary>"Em alta": up to six Events on sale with the largest share of tickets already taken.</summary>
    [HttpGet("trending", Name = "ListTrendingEvents")]
    [ProducesResponseType<IReadOnlyList<EventSummary>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<EventSummary>> Trending(CancellationToken cancellationToken) =>
        await listTrending.HandleAsync(new ListTrendingEventsQuery(), cancellationToken);

    /// <summary>Cities with upcoming published Events, in alphabetical order.</summary>
    [HttpGet("cities", Name = "ListCatalogCities")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<string>> Cities(CancellationToken cancellationToken) =>
        await listCities.HandleAsync(new ListCatalogCitiesQuery(), cancellationToken);

    /// <summary>A published Event with its Ticket Types (cheapest first) and how many units of each are left.</summary>
    /// <response code="404">No published Event has this id.</response>
    [HttpGet("{id:guid}", Name = "GetEvent")]
    [ProducesResponseType<EventDetails>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<EventDetails>> Get(
        Guid id,
        CancellationToken cancellationToken)
    {
        var details = await getEventDetails.HandleAsync(new GetEventDetailsQuery(id), cancellationToken);
        return details is null ? Problem(statusCode: StatusCodes.Status404NotFound, title: "Evento não encontrado.") : details;
    }
}
