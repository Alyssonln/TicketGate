using System.Security.Cryptography;
using System.Text;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Tickets;
using TicketGate.Domain.UnitTests.Events;

namespace TicketGate.Domain.UnitTests.Tickets;

public sealed class TicketTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero);
    private const string Token = "q3Vt7mXo1hLk2Zr9bNcA0w";

    [Fact]
    public void A_ticket_is_issued_valid_for_one_unit_of_an_item_of_a_paid_order()
    {
        var (order, item) = PaidOrder();
        var id = Guid.CreateVersion7();

        var ticket = Ticket.Issue(id, order, item, Token, Now);

        ticket.Id.ShouldBe(id);
        ticket.Status.ShouldBe(TicketStatus.Valid);
        ticket.OrderId.ShouldBe(order.Id);
        ticket.BuyerId.ShouldBe(order.BuyerId);
        ticket.EventId.ShouldBe(order.EventId);
        ticket.TicketTypeId.ShouldBe(item.TicketTypeId);
        ticket.TicketTypeName.ShouldBe("Pista");
        ticket.QrVersion.ShouldBe(1);
        ticket.IssuedAt.ShouldBe(Now);
    }

    [Fact]
    public void Only_the_sha256_of_the_qr_token_is_kept()
    {
        var (order, item) = PaidOrder();

        var ticket = Ticket.Issue(Guid.CreateVersion7(), order, item, Token, Now);

        ticket.TokenHash.ShouldBe(SHA256.HashData(Encoding.UTF8.GetBytes(Token)));
    }

    [Fact]
    public void A_ticket_needs_a_token_of_at_least_128_bits()
    {
        var (order, item) = PaidOrder();

        Should.Throw<DomainException>(() => Ticket.Issue(Guid.CreateVersion7(), order, item, "curto", Now));
    }

    [Fact]
    public void Tickets_are_issued_only_for_a_paid_order()
    {
        var @event = AnEvent.Build();
        var order = Order.Place(
            Guid.CreateVersion7(), @event, [new OrderItemRequest(@event.TicketTypes[0], 1)], OrderCode.New(), null, Now, Now.AddMinutes(17));

        Should.Throw<DomainException>(() => Ticket.Issue(Guid.CreateVersion7(), order, order.Items[0], Token, Now));
    }

    [Fact]
    public void The_buyer_names_the_holder_before_the_event_starts()
    {
        var (ticket, @event) = ATicket();

        ticket.SetHolder("  Bruno Lima ", Cpf.FromStored("52998224725"), @event, Now);

        ticket.HolderName.ShouldBe("Bruno Lima");
        ticket.HolderCpf.ShouldBe(Cpf.FromStored("52998224725"));
    }

    [Fact]
    public void The_holder_can_be_changed_and_cleared()
    {
        var (ticket, @event) = ATicket();
        ticket.SetHolder("Bruno Lima", Cpf.FromStored("52998224725"), @event, Now);

        ticket.SetHolder(" ", null, @event, Now);

        ticket.HolderName.ShouldBeNull();
        ticket.HolderCpf.ShouldBeNull();
    }

    [Fact]
    public void The_holder_cannot_change_once_the_event_has_started()
    {
        var (ticket, @event) = ATicket();

        Should.Throw<DomainException>(() => ticket.SetHolder("Bruno Lima", null, @event, @event.Schedule.StartsAt));
        ticket.HolderName.ShouldBeNull();
    }

    [Fact]
    public void The_holder_is_set_only_on_a_valid_ticket_of_that_event()
    {
        var (ticket, _) = ATicket();

        Should.Throw<DomainException>(() => ticket.SetHolder("Bruno Lima", null, AnEvent.Build(), Now));
    }

    [Fact]
    public void A_holder_name_has_at_most_100_characters()
    {
        var (ticket, @event) = ATicket();

        Should.Throw<DomainException>(() => ticket.SetHolder(new string('a', 101), null, @event, Now));
    }

    [Fact]
    public void A_new_qr_replaces_the_token_and_moves_to_the_next_version()
    {
        var (ticket, _) = ATicket();
        const string newToken = "Zx8Wq2Lk9Rt4Yp7Mn3Bv6c";

        ticket.RegenerateQr(newToken);

        ticket.QrVersion.ShouldBe(2);
        ticket.TokenHash.ShouldBe(SHA256.HashData(Encoding.UTF8.GetBytes(newToken)));
    }

    [Fact]
    public void A_new_qr_needs_a_token_of_at_least_128_bits()
    {
        var (ticket, _) = ATicket();

        Should.Throw<DomainException>(() => ticket.RegenerateQr("curto"));
        ticket.QrVersion.ShouldBe(1);
    }

    private static (Ticket Ticket, Event Event) ATicket()
    {
        var @event = AnEvent.Build();
        var (order, item) = PaidOrder(@event);
        return (Ticket.Issue(Guid.CreateVersion7(), order, item, Token, Now), @event);
    }

    private static (Order Order, OrderItem Item) PaidOrder(Event? @event = null)
    {
        @event ??= AnEvent.Build();
        var order = Order.Place(
            Guid.CreateVersion7(), @event, [new OrderItemRequest(@event.TicketTypes[0], 2)], OrderCode.New(), null, Now, Now.AddMinutes(17));
        order.MarkPaid(Now.AddMinutes(1));
        return (order, order.Items[0]);
    }
}
