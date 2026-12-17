using TicketGate.Domain.Events;

namespace TicketGate.Application.Catalog;

/// <summary>Port: the Event aggregate's persistence. It grows the write side with the Admin features.</summary>
public interface IEventRepository
{
    /// <summary>Published Events that have not ended at <paramref name="now"/>, soonest first, matching the filter.</summary>
    Task<IReadOnlyList<Event>> ListUpcomingPublishedAsync(
        CatalogFilter filter, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Every Event, drafts included, latest start first (the Administrator's list).</summary>
    Task<IReadOnlyList<Event>> ListAllAsync(CancellationToken cancellationToken);

    /// <summary>The Event with this id if it is published (ended or not); drafts are never shown to Buyers.</summary>
    Task<Event?> FindPublishedAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The Event with this id, drafts included, with its Ticket Types; changes to it are saved by the unit of work.</summary>
    Task<Event?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Saves a new Event with the unit of work.</summary>
    void Add(Event newEvent);
}

/// <summary>
/// What a Buyer narrows the catalog by. <see cref="Search"/> matches the name, the description (artists),
/// the venue or the city, ignoring case and accents. Dates are the Event's start date at the venue, inclusive.
/// </summary>
public sealed record CatalogFilter(
    string? Search = null,
    EventCategory? Category = null,
    string? City = null,
    DateOnly? From = null,
    DateOnly? To = null)
{
    public static CatalogFilter None { get; } = new();
}
