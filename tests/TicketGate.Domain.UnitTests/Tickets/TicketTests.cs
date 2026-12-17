using System.Security.Cryptography;
using System.Text;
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

    private static (Order Order, OrderItem Item) PaidOrder()
    {
        var @event = AnEvent.Build();
        var order = Order.Place(
            Guid.CreateVersion7(), @event, [new OrderItemRequest(@event.TicketTypes[0], 2)], OrderCode.New(), null, Now, Now.AddMinutes(17));
        order.MarkPaid(Now.AddMinutes(1));
        return (order, order.Items[0]);
    }
}
