using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;
using TicketGate.Application.Auditing;
using TicketGate.Application.Catalog;
using TicketGate.Domain.Events;

namespace TicketGate.Application.Admin;

/// <summary>
/// An Event as the Administrator's form edits it. Times are wall-clock times at the venue (no offset), like the
/// form takes them; <see cref="MissingForPublication"/> says what still keeps a draft from being published.
/// </summary>
public sealed record AdminEventDetails(
    Guid Id,
    string Name,
    string Description,
    EventCategory Category,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTime StartsAt,
    DateTime EndsAt,
    DateTime? SalesStartAt,
    DateTime SalesEndAt,
    int PurchaseLimit,
    EventStatus Status,
    Guid? CoverImageId,
    IReadOnlyList<PublicationRequirement> MissingForPublication,
    IReadOnlyList<AdminTicketType> TicketTypes)
{
    public static AdminEventDetails From(Event @event)
    {
        ArgumentNullException.ThrowIfNull(@event);

        var schedule = @event.Schedule;
        var timeZone = BrazilianTimeZones.Find(schedule.TimeZoneId);
        DateTime Local(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, timeZone).DateTime;

        return new AdminEventDetails(
            @event.Id,
            @event.Name,
            @event.Description,
            @event.Category,
            @event.Venue.Name,
            @event.Venue.City,
            @event.Venue.State,
            schedule.TimeZoneId,
            Local(schedule.StartsAt),
            Local(schedule.EndsAt),
            schedule.SalesStartAt is { } salesStartAt ? Local(salesStartAt) : null,
            Local(schedule.SalesEndAt),
            @event.PurchaseLimit,
            @event.Status,
            @event.CoverImageId,
            @event.MissingForPublication,
            [
                .. @event.TicketTypes
                    .OrderBy(t => t.Price.Amount)
                    .ThenBy(t => t.Name, StringComparer.Ordinal)
                    .ThenBy(t => t.Id)
                    .Select(t => new AdminTicketType(t.Id, t.Name, t.Price.Amount, t.Capacity, t.Available)),
            ]);
    }
}

/// <summary>A Ticket Type with its stock: <see cref="Available"/> is what is neither sold nor reserved.</summary>
public sealed record AdminTicketType(Guid Id, string Name, decimal Price, int Capacity, int Available);

public sealed record GetAdminEventDetailsQuery(Guid Id);

public sealed class GetAdminEventDetailsHandler(IEventRepository events) : IQueryHandler<GetAdminEventDetailsQuery, AdminEventDetails?>
{
    public async Task<AdminEventDetails?> HandleAsync(GetAdminEventDetailsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var @event = await events.FindAsync(query.Id, cancellationToken);
        return @event is null ? null : AdminEventDetails.From(@event);
    }
}

/// <summary>One line of an audit trail: when, what (and its detail, e.g. what an edit changed), and who (by name).</summary>
public sealed record AuditEntryView(DateTimeOffset At, string Action, Guid ActorId, string ActorName, string? Detail);

public sealed record GetEventHistoryQuery(Guid EventId);

/// <summary>Everything the Administrators did to an Event, oldest first; null when there is no such Event.</summary>
public sealed class GetEventHistoryHandler(IEventRepository events, IAuditLog audit, IAccountService accounts)
    : IQueryHandler<GetEventHistoryQuery, IReadOnlyList<AuditEntryView>?>
{
    public async Task<IReadOnlyList<AuditEntryView>?> HandleAsync(
        GetEventHistoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await events.FindAsync(query.EventId, cancellationToken) is null)
        {
            return null;
        }

        var entries = await audit.ListForAsync(query.EventId, cancellationToken);
        var names = new Dictionary<Guid, string>();
        foreach (var actorId in entries.Select(e => e.ActorId).Distinct())
        {
            names[actorId] = (await accounts.FindAsync(actorId, cancellationToken))?.Name ?? "Conta removida";
        }

        return [.. entries.Select(e => new AuditEntryView(e.At, e.Action, e.ActorId, names[e.ActorId], e.Detail))];
    }
}
