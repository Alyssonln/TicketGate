using TicketGate.Domain.Events;

namespace TicketGate.Domain.UnitTests.Events;

/// <summary>What an Event already on sale lets change: never what Buyers paid for by date or place.</summary>
public sealed class EventWithSalesTests
{
    private static readonly DateTimeOffset Start = AnEvent.DefaultStart;

    [Fact]
    public void Its_date_time_time_zone_or_venue_moving_is_told_apart_from_everything_else()
    {
        var @event = AnEvent.Build();
        var venue = @event.Venue;
        var schedule = @event.Schedule;

        @event.MovesDateOrVenue(venue with { }, EventSchedule.Create(
            schedule.TimeZoneId, schedule.StartsAt, schedule.EndsAt, salesEndAt: schedule.StartsAt.AddHours(1)))
            .ShouldBeFalse();
        @event.MovesDateOrVenue(venue, EventSchedule.Create(schedule.TimeZoneId, Start.AddHours(-1), schedule.EndsAt))
            .ShouldBeTrue();
        @event.MovesDateOrVenue(venue, EventSchedule.Create(schedule.TimeZoneId, schedule.StartsAt, schedule.EndsAt.AddHours(1)))
            .ShouldBeTrue();
        @event.MovesDateOrVenue(venue, EventSchedule.Create("America/Bahia", schedule.StartsAt, schedule.EndsAt))
            .ShouldBeTrue();
        @event.MovesDateOrVenue(venue with { Name = "Allianz Parque" }, schedule).ShouldBeTrue();
        @event.MovesDateOrVenue(venue with { City = "Campinas" }, schedule).ShouldBeTrue();
    }

    [Fact]
    public void Unpublishing_makes_a_published_event_a_draft_again()
    {
        var @event = AnEvent.Build();
        @event.Publish();

        @event.Unpublish();

        @event.Status.ShouldBe(EventStatus.Draft);
    }

    [Fact]
    public void A_draft_is_not_unpublished()
    {
        Should.Throw<DomainException>(() => AnEvent.Build().Unpublish());
    }
}
