using TicketGate.Domain.Events;

namespace TicketGate.Domain.UnitTests.Events;

/// <summary>Builds a valid draft Event, overriding only what a test cares about.</summary>
internal static class AnEvent
{
    public static readonly DateTimeOffset DefaultStart = new(2027, 3, 20, 0, 0, 0, TimeSpan.Zero);

    public static Event Build(
        DateTimeOffset? startsAt = null,
        DateTimeOffset? endsAt = null,
        DateTimeOffset? salesStartAt = null,
        DateTimeOffset? salesEndAt = null,
        string timeZoneId = "America/Sao_Paulo",
        bool withCover = true,
        params (string Name, decimal Price, int Capacity)[] ticketTypes)
    {
        var start = startsAt ?? DefaultStart;
        var @event = Event.CreateDraft(
            "Festival Aurora",
            "Uma noite de música.",
            EventCategory.Shows,
            new EventVenue("Arena Pacaembu", "São Paulo", "SP"),
            EventSchedule.Create(timeZoneId, start, endsAt ?? start.AddHours(4), salesStartAt, salesEndAt),
            Event.DefaultPurchaseLimit,
            start.AddDays(-60));

        foreach (var (name, price, capacity) in ticketTypes.Length > 0 ? ticketTypes : [("Pista", 180m, 100)])
        {
            @event.AddTicketType(name, Money.Brl(price), capacity, start.AddDays(-60));
        }

        if (withCover)
        {
            @event.SetCover(Guid.CreateVersion7());
        }

        return @event;
    }
}
