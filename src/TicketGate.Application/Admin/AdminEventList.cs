using TicketGate.Application.Abstractions;
using TicketGate.Application.Catalog;
using TicketGate.Domain.Events;

namespace TicketGate.Application.Admin;

/// <summary>An Event as the Administrator's list shows it, drafts included.</summary>
public sealed record AdminEventListItem(
    Guid Id,
    string Name,
    EventCategory Category,
    EventStatus Status,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset StartsAt);

public sealed record ListAllEventsQuery;

public sealed class ListAllEventsHandler(IEventRepository events)
    : IQueryHandler<ListAllEventsQuery, IReadOnlyList<AdminEventListItem>>
{
    public async Task<IReadOnlyList<AdminEventListItem>> HandleAsync(
        ListAllEventsQuery query, CancellationToken cancellationToken)
    {
        var all = await events.ListAllAsync(cancellationToken);
        return
        [
            .. all.Select(e => new AdminEventListItem(
                e.Id, e.Name, e.Category, e.Status, e.Venue.City, e.Venue.State, e.Schedule.TimeZoneId, e.Schedule.StartsAt)),
        ];
    }
}
