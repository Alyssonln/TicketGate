namespace TicketGate.Domain.Events;

/// <summary>Aggregate root: something that happens once, at one venue, for which Tickets are sold.</summary>
public sealed class Event
{
    public const int DefaultPurchaseLimit = 6;

    private readonly List<TicketType> _ticketTypes = [];

    private Event()
    {
        Name = null!;
        Description = null!;
        Venue = null!;
        Schedule = null!;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; }

    /// <summary>Plain text; line breaks are kept.</summary>
    public string Description { get; private set; }

    public EventCategory Category { get; private set; }
    public EventVenue Venue { get; private set; }
    public EventSchedule Schedule { get; private set; }

    /// <summary>How many Tickets one Buyer may hold for this Event.</summary>
    public int PurchaseLimit { get; private set; }

    public EventStatus Status { get; private set; }

    public IReadOnlyList<TicketType> TicketTypes => _ticketTypes;

    /// <summary>Units of every Ticket Type still for sale.</summary>
    public int AvailableTickets => _ticketTypes.Sum(t => t.Available);

    /// <summary>
    /// "A partir de": the price of the cheapest Ticket Type still for sale, or of the cheapest overall once
    /// everything is gone; null while there is no Ticket Type.
    /// </summary>
    public Money? LowestPrice =>
        (_ticketTypes.Where(t => t.Available > 0).MinBy(t => t.Price.Amount) ?? _ticketTypes.MinBy(t => t.Price.Amount))
            ?.Price;

    public static Event CreateDraft(
        string name,
        string description,
        EventCategory category,
        EventVenue venue,
        EventSchedule schedule,
        int purchaseLimit,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(venue);
        ArgumentNullException.ThrowIfNull(schedule);

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("An Event needs a name.");
        }

        venue.EnsureValid();

        if (purchaseLimit < 1)
        {
            throw new DomainException("The purchase limit must allow at least one Ticket.");
        }

        return new Event
        {
            Id = Guid.CreateVersion7(now),
            Name = name.Trim(),
            Description = description ?? "",
            Category = category,
            Venue = venue,
            Schedule = schedule,
            PurchaseLimit = purchaseLimit,
            Status = EventStatus.Draft,
        };
    }

    public TicketType AddTicketType(string name, Money price, int capacity, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(price);

        var ticketType = new TicketType(Guid.CreateVersion7(now), name, price, capacity);
        _ticketTypes.Add(ticketType);
        return ticketType;
    }

    /// <summary>Shows the Event to Buyers. The cover image requirement arrives with the cover upload.</summary>
    public void Publish()
    {
        if (_ticketTypes.Count == 0)
        {
            throw new DomainException("An Event needs at least one Ticket Type to be published.");
        }

        Status = EventStatus.Published;
    }

    public SalesStatus SalesStatusAt(DateTimeOffset now)
    {
        if (now >= Schedule.SalesEndAt)
        {
            return SalesStatus.Closed;
        }

        if (now < Schedule.SalesStartAt)
        {
            return SalesStatus.NotYetOpen;
        }

        return AvailableTickets == 0 ? SalesStatus.SoldOut : SalesStatus.Open;
    }
}
