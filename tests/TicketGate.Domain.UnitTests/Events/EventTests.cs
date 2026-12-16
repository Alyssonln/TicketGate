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
    public void A_published_event_is_shown_to_buyers()
    {
        var @event = AnEvent.Build();

        @event.Publish();

        @event.Status.ShouldBe(EventStatus.Published);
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
