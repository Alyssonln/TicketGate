using Microsoft.Extensions.Logging;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Orders;

/// <summary>Telling a Buyer's open pages that one of their Orders changed, once the change is committed.</summary>
internal static partial class OrderUpdates
{
    public static Task TellBuyerAsync(IOrderNotifier notifier, Order order, ILogger logger) =>
        TellBuyerAsync(notifier, order.BuyerId, order.Id, logger);

    /// <summary>Best effort: the change stands either way, and a page that misses this finds out by polling.</summary>
    public static async Task TellBuyerAsync(IOrderNotifier notifier, Guid buyerId, Guid orderId, ILogger logger)
    {
        try
        {
            await notifier.OrderChangedAsync(buyerId, orderId, CancellationToken.None);
        }
#pragma warning disable CA1031 // Whatever went wrong, the change is committed and the caller must not fail for this.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogNotifyFailed(logger, exception, orderId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Buyer of Order {OrderId} could not be told in real time")]
    private static partial void LogNotifyFailed(ILogger logger, Exception exception, Guid orderId);
}
