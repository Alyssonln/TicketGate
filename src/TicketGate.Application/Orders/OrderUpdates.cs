using Microsoft.Extensions.Logging;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Orders;

/// <summary>Telling a Buyer's open pages that one of their Orders changed, once the change is committed.</summary>
internal static partial class OrderUpdates
{
    /// <summary>Best effort: the change stands either way, and a page that misses this finds out by polling.</summary>
    public static async Task TellBuyerAsync(IOrderNotifier notifier, Order order, ILogger logger)
    {
        try
        {
            await notifier.OrderChangedAsync(order.BuyerId, order.Id, CancellationToken.None);
        }
#pragma warning disable CA1031 // Whatever went wrong, the change is committed and the caller must not fail for this.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogNotifyFailed(logger, exception, order.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Buyer of Order {OrderCode} could not be told in real time")]
    private static partial void LogNotifyFailed(ILogger logger, Exception exception, string orderCode);
}
