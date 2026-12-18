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

    /// <summary>The cover image, kept by the image storage; required to publish.</summary>
    public Guid? CoverImageId { get; private set; }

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
        var @event = new Event { Id = Guid.CreateVersion7(now), Status = EventStatus.Draft };
        @event.UpdateDetails(name, description, category, venue, schedule, purchaseLimit);
        return @event;
    }

    /// <summary>Replaces what the Administrator typed about the Event, under the same rules as creating it.</summary>
    public void UpdateDetails(
        string name,
        string description,
        EventCategory category,
        EventVenue venue,
        EventSchedule schedule,
        int purchaseLimit)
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

        Name = name.Trim();
        Description = description ?? "";
        Category = category;
        Venue = venue;
        Schedule = schedule;
        PurchaseLimit = purchaseLimit;
    }

    public TicketType AddTicketType(string name, Money price, int capacity, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(price);

        var ticketType = new TicketType(Guid.CreateVersion7(now), name, price, capacity);
        _ticketTypes.Add(ticketType);
        return ticketType;
    }

    /// <summary>
    /// Renames, reprices or resizes one of this Event's Ticket Types. Changing the capacity moves the units
    /// available by the same amount; it cannot drop below what is already taken.
    /// </summary>
    public void UpdateTicketType(Guid ticketTypeId, string name, Money price, int capacity)
    {
        ArgumentNullException.ThrowIfNull(price);
        FindTicketType(ticketTypeId).Update(name, price, capacity);
    }

    /// <summary>Removes one of this Event's Ticket Types; a published Event always keeps at least one.</summary>
    public void RemoveTicketType(Guid ticketTypeId)
    {
        var ticketType = FindTicketType(ticketTypeId);
        if (Status == EventStatus.Published && _ticketTypes.Count == 1)
        {
            throw new DomainException("A published Event keeps at least one Ticket Type.");
        }

        _ticketTypes.Remove(ticketType);
    }

    private TicketType FindTicketType(Guid ticketTypeId) =>
        _ticketTypes.Find(t => t.Id == ticketTypeId)
        ?? throw new DomainException($"The Ticket Type {ticketTypeId} is not one of this Event's.");

    /// <summary>Shows the Event to Buyers, once nothing is <see cref="MissingForPublication"/>.</summary>
    public void Publish()
    {
        if (MissingForPublication.Count > 0)
        {
            throw new DomainException(
                $"The Event cannot be published yet; it lacks: {string.Join(", ", MissingForPublication)}.");
        }

        Status = EventStatus.Published;
    }

    /// <summary>
    /// Takes the Event off the catalog, a draft again. Only an Event nobody ordered from may be: the caller checks
    /// that against the Orders (none, whatever became of them).
    /// </summary>
    public void Unpublish()
    {
        if (Status != EventStatus.Published)
        {
            throw new DomainException("Only a published Event is unpublished.");
        }

        Status = EventStatus.Draft;
    }

    /// <summary>
    /// Whether <paramref name="venue"/> and <paramref name="schedule"/> would move the Event in time or place: its
    /// start, end, time zone or venue. Once an Order is paid these are what the Buyer paid for, and stay.
    /// </summary>
    public bool MovesDateOrVenue(EventVenue venue, EventSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(venue);
        ArgumentNullException.ThrowIfNull(schedule);

        return venue != Venue
            || schedule.StartsAt != Schedule.StartsAt
            || schedule.EndsAt != Schedule.EndsAt
            || schedule.TimeZoneId != Schedule.TimeZoneId;
    }

    /// <summary>What still keeps this Event from being published; empty when it can be.</summary>
    public IReadOnlyList<PublicationRequirement> MissingForPublication
    {
        get
        {
            var missing = new List<PublicationRequirement>();
            if (_ticketTypes.Count == 0)
            {
                missing.Add(PublicationRequirement.TicketType);
            }

            if (CoverImageId is null)
            {
                missing.Add(PublicationRequirement.Cover);
            }

            return missing;
        }
    }

    /// <summary>Uses the stored image with this id as the cover, replacing any previous one.</summary>
    public void SetCover(Guid imageId)
    {
        if (imageId == Guid.Empty)
        {
            throw new DomainException("A cover needs an image.");
        }

        CoverImageId = imageId;
    }

    /// <summary>When the door opens: <paramref name="opensBefore"/> the start. It closes when the Event ends.</summary>
    public DateTimeOffset CheckInOpensAt(TimeSpan opensBefore) => Schedule.StartsAt - opensBefore;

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
