namespace TicketGate.Application.Orders;

/// <summary>Port: tells the Buyer's open pages, in real time, that one of their Orders changed.</summary>
public interface IOrderNotifier
{
    Task OrderChangedAsync(Guid buyerId, Guid orderId, CancellationToken cancellationToken);
}
