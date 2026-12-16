namespace TicketGate.Domain.Events;

/// <summary>
/// When an Event happens and when its Tickets are sold. Instants are kept in UTC; the time zone is the venue's,
/// used to show the Event's times as the venue sees them.
/// </summary>
public sealed class EventSchedule
{
    private EventSchedule()
    {
        TimeZoneId = null!;
    }

    public string TimeZoneId { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }

    /// <summary>When sales open; null means as soon as the Event is published.</summary>
    public DateTimeOffset? SalesStartAt { get; private set; }

    /// <summary>When sales close: by default when the Event starts, at the latest when it ends (sales at the door).</summary>
    public DateTimeOffset SalesEndAt { get; private set; }

    /// <summary>The calendar date of the start, at the venue.</summary>
    public DateOnly LocalStartDate =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(StartsAt, BrazilianTimeZones.Find(TimeZoneId)).DateTime);

    public static EventSchedule Create(
        string timeZoneId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateTimeOffset? salesStartAt = null,
        DateTimeOffset? salesEndAt = null)
    {
        BrazilianTimeZones.Find(timeZoneId);

        if (endsAt <= startsAt)
        {
            throw new DomainException("An Event must end after it starts.");
        }

        var salesEnd = salesEndAt ?? startsAt;
        if (salesEnd > endsAt)
        {
            throw new DomainException("Sales cannot end after the Event ends.");
        }

        if (salesStartAt >= salesEnd)
        {
            throw new DomainException("Sales must start before they end.");
        }

        return new EventSchedule
        {
            TimeZoneId = timeZoneId,
            StartsAt = startsAt.ToUniversalTime(),
            EndsAt = endsAt.ToUniversalTime(),
            SalesStartAt = salesStartAt?.ToUniversalTime(),
            SalesEndAt = salesEnd.ToUniversalTime(),
        };
    }

    public bool HasEndedAt(DateTimeOffset now) => now >= EndsAt;
}
