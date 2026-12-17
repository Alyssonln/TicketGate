using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using TicketGate.Api.Accounts;
using TicketGate.Application.Orders;

namespace TicketGate.Api.Orders;

/// <summary>
/// Real-time news of a Buyer's Orders, at <c>/api/hubs/orders</c>. Authenticated by the session cookie (ADR 0003);
/// each connection belongs to its user, and a message reaches only that user's connections. The client only
/// listens: <c>OrderChanged(orderId)</c> means "read this Order again".
/// </summary>
[Authorize(Policy = Policies.Buyer)]
public sealed class OrderHub : Hub
{
    public const string Path = "/api/hubs/orders";
    public const string OrderChanged = "OrderChanged";
}

/// <summary>Adapter: tells the Buyer's connections to <see cref="OrderHub"/>.</summary>
internal sealed class SignalROrderNotifier(IHubContext<OrderHub> hub) : IOrderNotifier
{
    // SignalR names a connection's user by its NameIdentifier claim: Identity's user id.
    public Task OrderChangedAsync(Guid buyerId, Guid orderId, CancellationToken cancellationToken) =>
        hub.Clients.User(buyerId.ToString()).SendAsync(OrderHub.OrderChanged, orderId, cancellationToken);
}
