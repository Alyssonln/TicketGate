using Microsoft.EntityFrameworkCore;
using TicketGate.Application.Catalog;
using TicketGate.Domain.Events;
using TicketGate.Infrastructure.Persistence;

namespace TicketGate.Infrastructure.Catalog;

internal sealed class EventRepository(TicketGateDbContext db) : IEventRepository
{
    private const string LikeEscape = "\\";

    public async Task<IReadOnlyList<Event>> ListUpcomingPublishedAsync(
        CatalogFilter filter, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var query = db.Events
            .AsNoTracking()
            .Include(e => e.TicketTypes)
            .Where(e => e.Status == EventStatus.Published && e.Schedule.EndsAt > now);

        if (filter.Category is { } category)
        {
            query = query.Where(e => e.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(filter.City))
        {
            var city = EscapeLike(filter.City.Trim());
            query = query.Where(e => EF.Functions.ILike(e.Venue.City, city, LikeEscape));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{EscapeLike(filter.Search.Trim())}%";
            query = query.Where(e =>
                EF.Functions.ILike(EF.Functions.Unaccent(e.Name), EF.Functions.Unaccent(pattern), LikeEscape)
                || EF.Functions.ILike(EF.Functions.Unaccent(e.Description), EF.Functions.Unaccent(pattern), LikeEscape)
                || EF.Functions.ILike(EF.Functions.Unaccent(e.Venue.Name), EF.Functions.Unaccent(pattern), LikeEscape)
                || EF.Functions.ILike(EF.Functions.Unaccent(e.Venue.City), EF.Functions.Unaccent(pattern), LikeEscape));
        }

        // The date filter is about the date at the venue, which depends on each Event's time zone. SQL narrows
        // with a day of margin on each side (Brazil is UTC-2 to UTC-5); the exact local date is checked below.
        if (filter.From is { } from)
        {
            var lowerBound = new DateTimeOffset(from.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(e => e.Schedule.StartsAt >= lowerBound);
        }

        if (filter.To is { } to)
        {
            var upperBound = new DateTimeOffset(to.AddDays(2).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            query = query.Where(e => e.Schedule.StartsAt < upperBound);
        }

        var events = await query
            .OrderBy(e => e.Schedule.StartsAt)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);

        return
        [
            .. events.Where(e =>
                (filter.From is null || e.Schedule.LocalStartDate >= filter.From)
                && (filter.To is null || e.Schedule.LocalStartDate <= filter.To)),
        ];
    }

    public async Task<IReadOnlyList<Event>> ListAllAsync(CancellationToken cancellationToken) =>
        await db.Events
            .AsNoTracking()
            .OrderByDescending(e => e.Schedule.StartsAt)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);

    public Task<Event?> FindPublishedAsync(Guid id, CancellationToken cancellationToken) =>
        db.Events
            .AsNoTracking()
            .Include(e => e.TicketTypes)
            .SingleOrDefaultAsync(e => e.Id == id && e.Status == EventStatus.Published, cancellationToken);

    public Task<Event?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Events.Include(e => e.TicketTypes).SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Event>> ListPublishedWithTicketTypesAsync(CancellationToken cancellationToken) =>
        await db.Events
            .AsNoTracking()
            .Include(e => e.TicketTypes)
            .Where(e => e.Status == EventStatus.Published)
            .ToListAsync(cancellationToken);

    public void Add(Event newEvent) => db.Events.Add(newEvent);

    public async Task<int?> SetTicketTypeCapacityAsync(Guid ticketTypeId, int capacity, CancellationToken cancellationToken)
    {
        // Both columns move by (capacity - Capacity) as the row stands when the UPDATE runs, under its row lock: an
        // Order taking units just before or after is counted, never overwritten (ADR 0002).
        var set = await db.Set<TicketType>()
            .Where(t => t.Id == ticketTypeId && t.Available + (capacity - t.Capacity) >= 0)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(t => t.Available, t => t.Available + (capacity - t.Capacity))
                    .SetProperty(t => t.Capacity, capacity),
                cancellationToken);
        if (set == 1)
        {
            return null;
        }

        return await db.Set<TicketType>()
            .Where(t => t.Id == ticketTypeId)
            .Select(t => t.Capacity - t.Available)
            .SingleAsync(cancellationToken);
    }

    public async Task<bool> UnpublishAsync(Guid eventId, CancellationToken cancellationToken) =>
        await db.Events
            .Where(e => e.Id == eventId && e.Status == EventStatus.Published && !db.Orders.Any(o => o.EventId == eventId))
            .ExecuteUpdateAsync(update => update.SetProperty(e => e.Status, EventStatus.Draft), cancellationToken) == 1;

    /// <summary>Makes user input match literally in LIKE: '%' and '_' are not wildcards there.</summary>
    private static string EscapeLike(string value) =>
        value.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
}
