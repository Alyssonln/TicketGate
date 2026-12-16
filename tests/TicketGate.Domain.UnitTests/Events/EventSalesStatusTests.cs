using TicketGate.Domain.Events;

namespace TicketGate.Domain.UnitTests.Events;

public sealed class EventSalesStatusTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 20, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Sales_have_not_opened_before_the_sales_start()
    {
        var @event = AnEvent.Build(salesStartAt: Start.AddDays(-10));

        @event.SalesStatusAt(Start.AddDays(-11)).ShouldBe(SalesStatus.NotYetOpen);
    }

    [Fact]
    public void Sales_are_open_from_the_sales_start_while_there_is_stock()
    {
        var @event = AnEvent.Build(salesStartAt: Start.AddDays(-10));

        @event.SalesStatusAt(Start.AddDays(-10)).ShouldBe(SalesStatus.Open);
    }

    [Fact]
    public void Without_a_sales_start_sales_are_open_right_away()
    {
        var @event = AnEvent.Build(salesStartAt: null);

        @event.SalesStatusAt(Start.AddDays(-59)).ShouldBe(SalesStatus.Open);
    }

    [Fact]
    public void Sales_close_by_default_when_the_event_starts()
    {
        var @event = AnEvent.Build(salesEndAt: null);

        @event.SalesStatusAt(Start.AddSeconds(-1)).ShouldBe(SalesStatus.Open);
        @event.SalesStatusAt(Start).ShouldBe(SalesStatus.Closed);
    }

    [Fact]
    public void Sales_extended_until_the_end_stay_open_while_the_event_happens()
    {
        var @event = AnEvent.Build(endsAt: Start.AddHours(4), salesEndAt: Start.AddHours(4));

        @event.SalesStatusAt(Start.AddHours(1)).ShouldBe(SalesStatus.Open);
        @event.SalesStatusAt(Start.AddHours(4)).ShouldBe(SalesStatus.Closed);
    }
}
