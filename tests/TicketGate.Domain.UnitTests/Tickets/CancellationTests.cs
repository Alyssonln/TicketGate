using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;
using TicketGate.Domain.UnitTests.Events;

namespace TicketGate.Domain.UnitTests.Tickets;

/// <summary>
/// Valid → CancellationRequested → Cancelled (approved) | Valid (refused); Valid → Cancelled by an Administrator.
/// An approved or direct cancellation gives the Ticket's unit price back.
/// </summary>
public sealed class CancellationTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero);
    private const string Token = "q3Vt7mXo1hLk2Zr9bNcA0w";
    private const string EndToEndId = "E99999999202701101200ABCDEFGHIJK";
    private static readonly Guid AdminId = Guid.CreateVersion7();

    [Fact]
    public void A_buyer_asks_to_cancel_a_valid_ticket_before_its_event_starts()
    {
        var (ticket, @event, _) = ATicket();

        var request = ticket.RequestCancellation(@event, "  Não vou poder ir ", Now);

        ticket.Status.ShouldBe(TicketStatus.CancellationRequested);
        request.ShouldSatisfyAllConditions(
            r => r.TicketId.ShouldBe(ticket.Id),
            r => r.OrderId.ShouldBe(ticket.OrderId),
            r => r.BuyerId.ShouldBe(ticket.BuyerId),
            r => r.EventId.ShouldBe(ticket.EventId),
            r => r.Reason.ShouldBe("Não vou poder ir"),
            r => r.Status.ShouldBe(CancellationRequestStatus.Pending),
            r => r.RequestedAt.ShouldBe(Now));
    }

    [Fact]
    public void The_reason_is_optional()
    {
        var (ticket, @event, _) = ATicket();

        ticket.RequestCancellation(@event, " ", Now).Reason.ShouldBeNull();
    }

    [Fact]
    public void Once_the_event_has_started_nothing_can_be_asked()
    {
        var (ticket, @event, _) = ATicket();

        Should.Throw<DomainException>(() => ticket.RequestCancellation(@event, null, @event.Schedule.StartsAt));
        ticket.Status.ShouldBe(TicketStatus.Valid);
    }

    [Fact]
    public void Only_a_valid_ticket_can_be_asked_to_be_cancelled()
    {
        var (ticket, @event, _) = ATicket();
        ticket.RequestCancellation(@event, null, Now);

        Should.Throw<DomainException>(() => ticket.RequestCancellation(@event, null, Now));
    }

    [Fact]
    public void A_reason_has_at_most_500_characters()
    {
        var (ticket, @event, _) = ATicket();

        Should.Throw<DomainException>(() => ticket.RequestCancellation(@event, new string('a', 501), Now));
    }

    [Fact]
    public void Approving_records_who_and_when()
    {
        var (ticket, @event, _) = ATicket();
        var request = ticket.RequestCancellation(@event, null, Now);

        request.Approve(AdminId, Now.AddHours(1));

        request.Status.ShouldBe(CancellationRequestStatus.Approved);
        (request.DecidedBy, request.DecidedAt).ShouldBe((AdminId, Now.AddHours(1)));
    }

    [Fact]
    public void Refusing_needs_a_reason_and_the_event_starting_refuses_with_nobody_deciding()
    {
        var (ticket, @event, _) = ATicket();
        var request = ticket.RequestCancellation(@event, null, Now);

        Should.Throw<DomainException>(() => request.Refuse(AdminId, " ", Now));
        request.Refuse(null, "O evento começou.", @event.Schedule.StartsAt);

        request.Status.ShouldBe(CancellationRequestStatus.Refused);
        request.RefusalReason.ShouldBe("O evento começou.");
        request.DecidedBy.ShouldBeNull();
    }

    [Fact]
    public void A_decided_request_is_not_decided_again()
    {
        var (ticket, @event, _) = ATicket();
        var request = ticket.RequestCancellation(@event, null, Now);
        request.Approve(AdminId, Now);

        Should.Throw<DomainException>(() => request.Refuse(AdminId, "Não.", Now));
        Should.Throw<DomainException>(() => request.Approve(AdminId, Now));
    }

    [Fact]
    public void An_administrator_cancels_a_valid_ticket_directly_with_a_reason()
    {
        var (ticket, _, _) = ATicket();

        Should.Throw<DomainException>(() => ticket.CancelByAdministrator(" "));
        ticket.CancelByAdministrator("Fraude no cartão");

        ticket.Status.ShouldBe(TicketStatus.Cancelled);
        Should.Throw<DomainException>(() => ticket.CancelByAdministrator("De novo"));
    }

    [Fact]
    public void A_cancelled_ticket_gives_its_unit_price_back_from_the_pix_that_paid_its_order()
    {
        var (ticket, _, order) = ATicket();

        var refund = Refund.OfCancelledTicket(order, ticket, EndToEndId, Now);

        refund.ShouldSatisfyAllConditions(
            r => r.OrderId.ShouldBe(order.Id),
            r => r.TicketId.ShouldBe(ticket.Id),
            r => r.BuyerId.ShouldBe(order.BuyerId),
            r => r.EndToEndId.ShouldBe(EndToEndId),
            r => r.Amount.ShouldBe(Money.Brl(180m)),
            r => r.Reason.ShouldBe(RefundReason.TicketCancelled),
            r => r.Status.ShouldBe(RefundStatus.Requested));
    }

    [Fact]
    public void A_ticket_is_given_back_only_from_its_own_order()
    {
        var (ticket, _, _) = ATicket();
        var (_, _, another) = ATicket();

        Should.Throw<DomainException>(() => Refund.OfCancelledTicket(another, ticket, EndToEndId, Now));
    }

    private static (Ticket Ticket, Event Event, Order Order) ATicket()
    {
        var @event = AnEvent.Build();
        var order = Order.Place(
            Guid.CreateVersion7(), @event, [new OrderItemRequest(@event.TicketTypes[0], 2)], OrderCode.New(), null, Now, Now.AddMinutes(17));
        order.MarkPaid(Now.AddMinutes(1));
        return (Ticket.Issue(Guid.CreateVersion7(), order, order.Items[0], Token, Now), @event, order);
    }
}
