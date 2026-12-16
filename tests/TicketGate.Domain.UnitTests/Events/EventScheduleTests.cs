using TicketGate.Domain.Events;

namespace TicketGate.Domain.UnitTests.Events;

public sealed class EventScheduleTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 20, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_end_must_come_after_the_start()
    {
        Should.Throw<DomainException>(() => EventSchedule.Create("America/Sao_Paulo", Start, Start));
    }

    [Theory]
    [InlineData("America/New_York")]
    [InlineData("Europe/Lisbon")]
    [InlineData("Not/AZone")]
    public void Only_brazilian_time_zones_are_accepted(string timeZoneId)
    {
        Should.Throw<DomainException>(() => EventSchedule.Create(timeZoneId, Start, Start.AddHours(2)));
    }

    [Theory]
    [InlineData("America/Manaus")]
    [InlineData("America/Rio_Branco")]
    [InlineData("America/Noronha")]
    public void Brazilian_time_zones_are_accepted(string timeZoneId)
    {
        EventSchedule.Create(timeZoneId, Start, Start.AddHours(2)).TimeZoneId.ShouldBe(timeZoneId);
    }

    [Fact]
    public void Sales_cannot_end_after_the_event_ends()
    {
        Should.Throw<DomainException>(() =>
            EventSchedule.Create("America/Sao_Paulo", Start, Start.AddHours(2), salesEndAt: Start.AddHours(3)));
    }

    [Fact]
    public void Sales_must_start_before_they_end()
    {
        Should.Throw<DomainException>(() =>
            EventSchedule.Create("America/Sao_Paulo", Start, Start.AddHours(2), salesStartAt: Start));
    }

    [Fact]
    public void Instants_are_kept_in_utc()
    {
        var localStart = new DateTimeOffset(2027, 3, 20, 21, 0, 0, TimeSpan.FromHours(-4));

        var schedule = EventSchedule.Create("America/Manaus", localStart, localStart.AddHours(3));

        schedule.StartsAt.Offset.ShouldBe(TimeSpan.Zero);
        schedule.StartsAt.ShouldBe(localStart);
        schedule.SalesEndAt.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void The_local_start_date_is_the_date_at_the_venue()
    {
        // 01:30 UTC on the 21st is still 21:30 of the 20th in Manaus (UTC-4).
        var schedule = EventSchedule.Create(
            "America/Manaus", new DateTimeOffset(2027, 3, 21, 1, 30, 0, TimeSpan.Zero), Start.AddDays(2));

        schedule.LocalStartDate.ShouldBe(new DateOnly(2027, 3, 20));
    }

    [Fact]
    public void An_event_has_ended_once_its_end_is_reached()
    {
        var schedule = EventSchedule.Create("America/Sao_Paulo", Start, Start.AddHours(2));

        schedule.HasEndedAt(Start.AddHours(2).AddSeconds(-1)).ShouldBeFalse();
        schedule.HasEndedAt(Start.AddHours(2)).ShouldBeTrue();
    }
}
