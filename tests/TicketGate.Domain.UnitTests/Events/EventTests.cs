using TicketGate.Domain.Events;

namespace TicketGate.Domain.UnitTests.Events;

public sealed class EventTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_event_is_a_draft_with_the_default_purchase_limit()
    {
        var @event = AnEvent.Build();

        @event.Status.ShouldBe(EventStatus.Draft);
        @event.PurchaseLimit.ShouldBe(6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_event_needs_a_name(string name)
    {
        Should.Throw<DomainException>(() => Create(name: name));
    }

    [Theory]
    [InlineData("XX")]
    [InlineData("sp")]
    [InlineData("São Paulo")]
    public void The_venue_must_be_in_a_brazilian_state(string state)
    {
        Should.Throw<DomainException>(() => Create(venue: new EventVenue("Arena", "Cidade", state)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void The_purchase_limit_must_allow_at_least_one_ticket(int purchaseLimit)
    {
        Should.Throw<DomainException>(() => Create(purchaseLimit: purchaseLimit));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void A_ticket_type_needs_a_positive_capacity(int capacity)
    {
        var @event = AnEvent.Build();

        Should.Throw<DomainException>(() => @event.AddTicketType("VIP", Money.Brl(420), capacity, Now));
    }

    [Fact]
    public void A_new_ticket_type_has_its_whole_capacity_available()
    {
        var @event = AnEvent.Build();

        var vip = @event.AddTicketType("VIP", Money.Brl(420), 30, Now);

        vip.Available.ShouldBe(30);
        @event.TicketTypes.ShouldContain(vip);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(10.005)]
    public void Money_is_never_negative_nor_finer_than_cents(decimal amount)
    {
        Should.Throw<DomainException>(() => Money.Brl(amount));
    }

    [Fact]
    public void Publishing_needs_at_least_one_ticket_type()
    {
        var @event = Create();

        Should.Throw<DomainException>(@event.Publish);
        @event.Status.ShouldBe(EventStatus.Draft);
    }

    [Fact]
    public void Publishing_needs_a_cover_image()
    {
        var @event = AnEvent.Build(withCover: false);

        Should.Throw<DomainException>(@event.Publish);
        @event.MissingForPublication.ShouldBe([PublicationRequirement.Cover]);
    }

    [Fact]
    public void A_bare_draft_lists_everything_missing_for_publication()
    {
        var @event = Create();

        @event.MissingForPublication.ShouldBe([PublicationRequirement.TicketType, PublicationRequirement.Cover]);
    }

    [Fact]
    public void A_published_event_is_shown_to_buyers()
    {
        var @event = AnEvent.Build();

        @event.Publish();

        @event.Status.ShouldBe(EventStatus.Published);
    }

    [Fact]
    public void Editing_replaces_the_details_and_keeps_the_status()
    {
        var @event = AnEvent.Build();
        @event.Publish();
        var schedule = EventSchedule.Create("America/Manaus", Now.AddDays(10), Now.AddDays(10).AddHours(2));

        @event.UpdateDetails(
            "  Jazz no Rio Negro ",
            "Quarteto Igarapé.",
            EventCategory.TheaterAndComedy,
            new EventVenue("Teatro Amazonas", "Manaus", "AM"),
            schedule,
            4);

        @event.Name.ShouldBe("Jazz no Rio Negro");
        @event.Description.ShouldBe("Quarteto Igarapé.");
        @event.Category.ShouldBe(EventCategory.TheaterAndComedy);
        @event.Venue.ShouldBe(new EventVenue("Teatro Amazonas", "Manaus", "AM"));
        @event.Schedule.ShouldBeSameAs(schedule);
        @event.PurchaseLimit.ShouldBe(4);
        @event.Status.ShouldBe(EventStatus.Published);
    }

    [Fact]
    public void Editing_checks_the_same_rules_as_creating()
    {
        var @event = AnEvent.Build();

        Should.Throw<DomainException>(() => @event.UpdateDetails(
            "Festival", "", EventCategory.Shows, new EventVenue("Arena", "Cidade", "XX"), @event.Schedule, 6));
        Should.Throw<DomainException>(() => @event.UpdateDetails(
            "Festival", "", EventCategory.Shows, @event.Venue, @event.Schedule, 0));
        @event.Name.ShouldBe("Festival Aurora");
    }

    [Fact]
    public void Changing_a_ticket_types_capacity_moves_what_is_available_by_the_same_amount()
    {
        var @event = AnEvent.Build(ticketTypes: [("Pista", 180m, 100)]);
        var pista = @event.TicketTypes[0];

        @event.UpdateTicketType(pista.Id, " Pista Premium ", Money.Brl(200), 120);

        pista.Name.ShouldBe("Pista Premium");
        pista.Price.ShouldBe(Money.Brl(200));
        pista.Capacity.ShouldBe(120);
        pista.Available.ShouldBe(120);
    }

    [Fact]
    public void Updating_a_ticket_type_of_another_event_is_refused()
    {
        var @event = AnEvent.Build();

        Should.Throw<DomainException>(() => @event.UpdateTicketType(Guid.CreateVersion7(), "VIP", Money.Brl(1), 1));
    }

    [Fact]
    public void A_draft_can_lose_all_its_ticket_types()
    {
        var @event = AnEvent.Build(ticketTypes: [("Pista", 180m, 100)]);

        @event.RemoveTicketType(@event.TicketTypes[0].Id);

        @event.TicketTypes.ShouldBeEmpty();
    }

    [Fact]
    public void A_published_event_keeps_at_least_one_ticket_type()
    {
        var @event = AnEvent.Build(ticketTypes: [("Pista", 180m, 100), ("VIP", 420m, 10)]);
        @event.Publish();

        @event.RemoveTicketType(@event.TicketTypes[1].Id);

        Should.Throw<DomainException>(() => @event.RemoveTicketType(@event.TicketTypes[0].Id));
        @event.TicketTypes.Count.ShouldBe(1);
    }

    [Fact]
    public void The_lowest_price_is_the_cheapest_ticket_type()
    {
        var @event = AnEvent.Build(ticketTypes: [("VIP", 420m, 10), ("Meia", 90m, 10), ("Pista", 180m, 10)]);

        @event.LowestPrice.ShouldBe(Money.Brl(90));
    }

    private static Event Create(
        string name = "Festival Aurora", EventVenue? venue = null, int purchaseLimit = Event.DefaultPurchaseLimit) =>
        Event.CreateDraft(
            name,
            "",
            EventCategory.Shows,
            venue ?? new EventVenue("Arena Pacaembu", "São Paulo", "SP"),
            EventSchedule.Create("America/Sao_Paulo", Now.AddDays(30), Now.AddDays(30).AddHours(3)),
            purchaseLimit,
            Now);
}
