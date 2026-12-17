using TicketGate.Domain.Events;

namespace TicketGate.Application.Catalog;

/// <summary>An Event as the catalog lists it. Times are UTC; <see cref="TimeZone"/> is the venue's IANA zone.</summary>
public sealed record EventSummary(
    Guid Id,
    string Name,
    EventCategory Category,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset? SalesStartAt,
    SalesStatus SalesStatus,
    decimal? LowestPrice,
    int AvailableTickets,
    Guid? CoverImageId)
{
    public static EventSummary From(Event @event, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(@event);

        return new EventSummary(
            @event.Id,
            @event.Name,
            @event.Category,
            @event.Venue.Name,
            @event.Venue.City,
            @event.Venue.State,
            @event.Schedule.TimeZoneId,
            @event.Schedule.StartsAt,
            @event.Schedule.EndsAt,
            @event.Schedule.SalesStartAt,
            @event.SalesStatusAt(now),
            @event.LowestPrice?.Amount,
            @event.AvailableTickets,
            @event.CoverImageId);
    }
}

/// <summary>An Event's page: everything a Buyer needs before choosing Tickets.</summary>
public sealed record EventDetails(
    Guid Id,
    string Name,
    string Description,
    EventCategory Category,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset? SalesStartAt,
    SalesStatus SalesStatus,
    int PurchaseLimit,
    IReadOnlyList<TicketTypeAvailability> TicketTypes,
    Guid? CoverImageId)
{
    public static EventDetails From(Event @event, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(@event);

        return new EventDetails(
            @event.Id,
            @event.Name,
            @event.Description,
            @event.Category,
            @event.Venue.Name,
            @event.Venue.City,
            @event.Venue.State,
            @event.Schedule.TimeZoneId,
            @event.Schedule.StartsAt,
            @event.Schedule.EndsAt,
            @event.Schedule.SalesStartAt,
            @event.SalesStatusAt(now),
            @event.PurchaseLimit,
            [
                .. @event.TicketTypes
                    .OrderBy(t => t.Price.Amount)
                    .ThenBy(t => t.Name, StringComparer.Ordinal)
                    .Select(t => new TicketTypeAvailability(t.Id, t.Name, t.Price.Amount, t.Available)),
            ],
            @event.CoverImageId);
    }
}

/// <summary>A Ticket Type's price and how many units are still for sale.</summary>
public sealed record TicketTypeAvailability(Guid Id, string Name, decimal Price, int Available);
