using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.UnitTests.Events;

namespace TicketGate.Domain.UnitTests.Refunds;

public sealed class RefundTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 12, 0, 0, TimeSpan.Zero);
    private const string EndToEndId = "E99999999202701101200ABCDEFGHIJK";

    [Fact]
    public void A_late_pix_is_given_back_in_full_for_its_order_and_buyer()
    {
        var order = AnOrder();

        var refund = Refund.OfLatePix(order, EndToEndId, 360m, Now);

        refund.OrderId.ShouldBe(order.Id);
        refund.BuyerId.ShouldBe(order.BuyerId);
        refund.EndToEndId.ShouldBe(EndToEndId);
        refund.Amount.ShouldBe(Money.Brl(360m));
        refund.Reason.ShouldBe(RefundReason.LatePix);
        refund.Status.ShouldBe(RefundStatus.Requested);
        refund.RequestedAt.ShouldBe(Now);
        refund.CompletedAt.ShouldBeNull();
    }

    [Fact]
    public void Its_id_at_the_provider_is_its_own_id_in_hex_and_reads_back()
    {
        var refund = Refund.OfLatePix(AnOrder(), EndToEndId, 1m, Now);

        refund.ProviderId.ShouldBe(refund.Id.ToString("N"));
        Refund.IdFromProviderId(refund.ProviderId).ShouldBe(refund.Id);
        Refund.IdFromProviderId("not-ours").ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Nothing_or_less_cannot_be_given_back(decimal amount)
    {
        Should.Throw<DomainException>(() => Refund.OfLatePix(AnOrder(), EndToEndId, amount, Now));
    }

    private static Order AnOrder()
    {
        var @event = AnEvent.Build();
        return Order.Place(
            Guid.CreateVersion7(), @event, [new OrderItemRequest(@event.TicketTypes[0], 2)], OrderCode.New(), null, Now.AddMinutes(-20), Now.AddMinutes(-3));
    }
}
