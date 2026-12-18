using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Tickets;
using TicketGate.Domain.UnitTests.Events;

namespace TicketGate.Domain.UnitTests.Tickets;

/// <summary>
/// A Valid Ticket of the Event is let in once, from 3 hours before the start until the end; every other scan is
/// refused with its reason, in the order the door needs them.
/// </summary>
public sealed class CheckInTests
{
    private const string Token = "q3Vt7mXo1hLk2Zr9bNcA0w";
    private static readonly TimeSpan OpensBefore = TimeSpan.FromHours(3);
    private static readonly DateTimeOffset Start = AnEvent.DefaultStart;
    private static readonly Guid AdminId = Guid.CreateVersion7();

    [Fact]
    public void A_valid_ticket_of_the_event_is_let_in_and_records_who_and_when()
    {
        var (ticket, @event) = ATicket();

        ticket.WhyNotCheckIn(@event, Start.AddMinutes(-30), OpensBefore).ShouldBeNull();
        ticket.CheckIn(@event, Start.AddMinutes(-30), OpensBefore, AdminId);

        ticket.Status.ShouldBe(TicketStatus.CheckedIn);
        (ticket.CheckedInAt, ticket.CheckedInBy).ShouldBe((Start.AddMinutes(-30), AdminId));
    }

    [Fact]
    public void Check_in_opens_three_hours_before_the_start_and_closes_when_the_event_ends()
    {
        var (ticket, @event) = ATicket();

        ticket.WhyNotCheckIn(@event, Start.AddHours(-3).AddSeconds(-1), OpensBefore).ShouldBe(CheckInRefusal.NotOpenYet);
        ticket.WhyNotCheckIn(@event, Start.AddHours(-3), OpensBefore).ShouldBeNull();
        ticket.WhyNotCheckIn(@event, @event.Schedule.EndsAt.AddSeconds(-1), OpensBefore).ShouldBeNull();
        ticket.WhyNotCheckIn(@event, @event.Schedule.EndsAt, OpensBefore).ShouldBe(CheckInRefusal.EventEnded);
        @event.CheckInOpensAt(OpensBefore).ShouldBe(Start.AddHours(-3));
    }

    [Fact]
    public void A_ticket_of_another_event_is_refused_first()
    {
        var (ticket, _) = ATicket();

        ticket.WhyNotCheckIn(AnEvent.Build(), Start, OpensBefore).ShouldBe(CheckInRefusal.OtherEvent);
    }

    [Fact]
    public void A_used_ticket_is_refused_before_the_window_is_looked_at()
    {
        var (ticket, @event) = ATicket();
        ticket.CheckIn(@event, Start, OpensBefore, AdminId);

        ticket.WhyNotCheckIn(@event, Start, OpensBefore).ShouldBe(CheckInRefusal.AlreadyUsed);
        ticket.WhyNotCheckIn(@event, @event.Schedule.EndsAt.AddHours(1), OpensBefore).ShouldBe(CheckInRefusal.AlreadyUsed);
        Should.Throw<DomainException>(() => ticket.CheckIn(@event, Start, OpensBefore, AdminId));
    }

    [Fact]
    public void A_cancelled_ticket_and_one_waiting_for_its_cancellation_are_refused()
    {
        var (cancelled, @event) = ATicket();
        cancelled.CancelByAdministrator("Fraude");
        var (pending, other) = ATicket();
        pending.RequestCancellation(other, null, Start.AddDays(-1));

        cancelled.WhyNotCheckIn(@event, Start, OpensBefore).ShouldBe(CheckInRefusal.Cancelled);
        pending.WhyNotCheckIn(other, Start, OpensBefore).ShouldBe(CheckInRefusal.CancellationPending);
    }

    private static (Ticket Ticket, Event Event) ATicket()
    {
        var @event = AnEvent.Build();
        var now = Start.AddDays(-10);
        var order = Order.Place(
            Guid.CreateVersion7(), @event, [new OrderItemRequest(@event.TicketTypes[0], 1)], OrderCode.New(), null, now, now.AddMinutes(17));
        order.MarkPaid(now.AddMinutes(1));
        return (Ticket.Issue(Guid.CreateVersion7(), order, order.Items[0], Token, now), @event);
    }
}
