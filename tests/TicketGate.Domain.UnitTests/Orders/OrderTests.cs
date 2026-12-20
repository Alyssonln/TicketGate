using System.Text.RegularExpressions;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.UnitTests.Events;

namespace TicketGate.Domain.UnitTests.Orders;

public sealed partial class OrderTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Buyer = Guid.CreateVersion7();

    [Fact]
    public void A_new_order_awaits_payment_with_prices_frozen_and_a_total()
    {
        var @event = AnEvent.Build(ticketTypes: [("Pista", 180m, 100), ("VIP", 420.5m, 10)]);
        var (pista, vip) = (@event.TicketTypes[0], @event.TicketTypes[1]);

        var order = Place(@event, (pista, 2), (vip, 1));

        order.Status.ShouldBe(OrderStatus.AwaitingPayment);
        order.BuyerId.ShouldBe(Buyer);
        order.EventId.ShouldBe(@event.Id);
        order.Items.Select(i => (i.TicketTypeId, i.TicketTypeName, i.UnitPrice, i.Quantity)).ShouldBe([
            (pista.Id, "Pista", Money.Brl(180), 2),
            (vip.Id, "VIP", Money.Brl(420.5m), 1),
        ]);
        order.Total.ShouldBe(Money.Brl(780.5m));
        order.CreatedAt.ShouldBe(Now);
        order.ExpiresAt.ShouldBe(Now.AddMinutes(17));
    }

    [Fact]
    public void An_order_code_is_short_readable_and_unambiguous()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => OrderCode.New()).ToList();

        codes.ShouldAllBe(code => ReadableCode().IsMatch(code));
        codes.Distinct().Count().ShouldBeGreaterThan(190);
    }

    [Fact]
    public void The_txid_of_its_charge_comes_from_the_order_id()
    {
        var order = Place(AnEvent.Build(), (null, 1));

        order.ChargeTxid.ShouldBe(order.Id.ToString("N"));
        order.ChargeTxid.Length.ShouldBe(32);
    }

    [Fact]
    public void The_order_a_charge_belongs_to_is_found_from_its_txid()
    {
        var order = Place(AnEvent.Build(), (null, 1));

        Order.IdFromChargeTxid(order.ChargeTxid).ShouldBe(order.Id);
        Order.IdFromChargeTxid("naoexisteessacobrancanaplataforma").ShouldBeNull();
    }

    [Fact]
    public void An_order_needs_at_least_one_ticket()
    {
        Should.Throw<DomainException>(() => Order.Place(Buyer, AnEvent.Build(), [], "TG-ABCDEF", null, Now, Now.AddMinutes(17)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Each_item_needs_a_positive_quantity(int quantity)
    {
        Should.Throw<DomainException>(() => Place(AnEvent.Build(), (null, quantity)));
    }

    [Fact]
    public void An_order_cannot_mix_events()
    {
        var other = AnEvent.Build().TicketTypes[0];

        Should.Throw<DomainException>(() => Place(AnEvent.Build(), (other, 1)));
    }

    [Fact]
    public void A_ticket_type_appears_once_per_order()
    {
        var @event = AnEvent.Build();

        Should.Throw<DomainException>(() => Place(@event, (@event.TicketTypes[0], 1), (@event.TicketTypes[0], 2)));
    }

    [Fact]
    public void An_order_awaiting_payment_counts_as_expired_from_its_expiry_on()
    {
        var order = Place(AnEvent.Build(), (null, 1));

        order.IsExpiredAt(order.ExpiresAt.AddTicks(-1)).ShouldBeFalse();
        order.IsExpiredAt(order.ExpiresAt).ShouldBeTrue();
    }

    [Fact]
    public void The_charge_issued_for_it_is_kept_and_the_reservation_ends_a_margin_after_it()
    {
        var order = Place(AnEvent.Build(), (null, 1));

        // The Gateway's own clock says when the Charge ends; the Reservation follows it, not the request time.
        order.AttachCharge("00020101021226...6304ABCD", Now.AddMinutes(15).AddSeconds(3), TimeSpan.FromMinutes(2), Now.AddSeconds(1));

        order.PixCopiaECola.ShouldBe("00020101021226...6304ABCD");
        order.ChargeIssuedAt.ShouldBe(Now.AddSeconds(1));
        order.ChargeExpiresAt.ShouldBe(Now.AddMinutes(15).AddSeconds(3));
        order.ExpiresAt.ShouldBe(Now.AddMinutes(17).AddSeconds(3));
    }

    [Fact]
    public void Paying_an_order_awaiting_payment_marks_it_paid_and_announces_it()
    {
        var order = Place(AnEvent.Build(), (null, 2));

        order.MarkPaid(Now.AddMinutes(3));

        order.Status.ShouldBe(OrderStatus.Paid);
        order.PaidAt.ShouldBe(Now.AddMinutes(3));
        order.DomainEvents.ShouldBe([new OrderPaid(order)]);
    }

    [Fact]
    public void A_pix_paid_once_the_reservation_ended_does_not_pay_the_order()
    {
        var order = Place(AnEvent.Build(), (null, 1));

        Should.Throw<DomainException>(() => order.MarkPaid(order.ExpiresAt));
        order.Status.ShouldBe(OrderStatus.AwaitingPayment);
        order.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void An_order_can_expire_once_its_charge_did_before_its_reservation_ends()
    {
        var order = Place(AnEvent.Build(), (null, 1));
        order.AttachCharge("00020101021226...6304ABCD", Now.AddMinutes(15), TimeSpan.FromMinutes(2), Now);

        Should.Throw<DomainException>(() => order.Expire(Now.AddMinutes(15).AddTicks(-1)));
        order.Expire(Now.AddMinutes(15));

        order.Status.ShouldBe(OrderStatus.Expired);
        order.DomainEvents.ShouldContain(new OrderExpired(order));
    }

    [Fact]
    public void An_order_is_paid_only_once()
    {
        var order = Place(AnEvent.Build(), (null, 1));
        order.MarkPaid(Now.AddMinutes(1));

        Should.Throw<DomainException>(() => order.MarkPaid(Now.AddMinutes(2)));
    }

    /// <summary>Places an order now, reserved for 17 minutes; a null Ticket Type means the Event's first.</summary>
    private static Order Place(Event @event, params (TicketType? TicketType, int Quantity)[] items) =>
        Order.Place(
            Buyer,
            @event,
            [.. items.Select(i => new OrderItemRequest(i.TicketType ?? @event.TicketTypes[0], i.Quantity))],
            OrderCode.New(),
            idempotencyKey: null,
            Now,
            Now.AddMinutes(17));

    [GeneratedRegex("^TG-[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{6}$")]
    private static partial Regex ReadableCode();
}
