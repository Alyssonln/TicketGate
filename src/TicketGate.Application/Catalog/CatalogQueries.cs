using System.Globalization;
using TicketGate.Application.Abstractions;
using TicketGate.Domain.Events;

namespace TicketGate.Application.Catalog;

public sealed record ListEventsQuery(CatalogFilter Filter);

public sealed class ListEventsHandler(IEventRepository events, TimeProvider clock)
    : IQueryHandler<ListEventsQuery, IReadOnlyList<EventSummary>>
{
    public async Task<IReadOnlyList<EventSummary>> HandleAsync(ListEventsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var now = clock.GetUtcNow();
        var upcoming = await events.ListUpcomingPublishedAsync(query.Filter, now, cancellationToken);
        return [.. upcoming.Select(e => EventSummary.From(e, now))];
    }
}

public sealed record ListTrendingEventsQuery;

/// <summary>
/// "Em alta": Events on sale with the largest share of their capacity already sold or reserved.
/// The catalog is small (tens of Events), so ranking happens in memory.
/// </summary>
public sealed class ListTrendingEventsHandler(IEventRepository events, TimeProvider clock)
    : IQueryHandler<ListTrendingEventsQuery, IReadOnlyList<EventSummary>>
{
    public const int Size = 6;

    public async Task<IReadOnlyList<EventSummary>> HandleAsync(
        ListTrendingEventsQuery query, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var upcoming = await events.ListUpcomingPublishedAsync(CatalogFilter.None, now, cancellationToken);

        return
        [
            .. upcoming
                .Where(e => e.SalesStatusAt(now) == SalesStatus.Open)
                .OrderByDescending(ShareTaken)
                .ThenBy(e => e.Schedule.StartsAt)
                .Take(Size)
                .Select(e => EventSummary.From(e, now)),
        ];
    }

    private static double ShareTaken(Event @event)
    {
        var capacity = @event.TicketTypes.Sum(t => t.Capacity);
        return capacity == 0 ? 0 : 1 - ((double)@event.AvailableTickets / capacity);
    }
}

public sealed record ListCatalogCitiesQuery;

/// <summary>Cities with upcoming published Events, for the city filter and the highlight stripe.</summary>
public sealed class ListCatalogCitiesHandler(IEventRepository events, TimeProvider clock)
    : IQueryHandler<ListCatalogCitiesQuery, IReadOnlyList<string>>
{
    private static readonly StringComparer PortugueseOrder = StringComparer.Create(new CultureInfo("pt-BR"), ignoreCase: true);

    public async Task<IReadOnlyList<string>> HandleAsync(ListCatalogCitiesQuery query, CancellationToken cancellationToken)
    {
        var upcoming = await events.ListUpcomingPublishedAsync(CatalogFilter.None, clock.GetUtcNow(), cancellationToken);

        return [.. upcoming.Select(e => e.Venue.City).Distinct(StringComparer.Ordinal).Order(PortugueseOrder)];
    }
}

public sealed record GetEventDetailsQuery(Guid Id);

public sealed class GetEventDetailsHandler(IEventRepository events, TimeProvider clock)
    : IQueryHandler<GetEventDetailsQuery, EventDetails?>
{
    public async Task<EventDetails?> HandleAsync(GetEventDetailsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var @event = await events.FindPublishedAsync(query.Id, cancellationToken);
        return @event is null ? null : EventDetails.From(@event, clock.GetUtcNow());
    }
}
