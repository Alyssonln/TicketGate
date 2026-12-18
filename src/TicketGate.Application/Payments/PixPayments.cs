using Microsoft.Extensions.Logging;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Orders;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Payments;

/// <summary>
/// Applies a Pix the provider received, however the platform heard of it (its webhook, or asking for the Charge).
/// In one transaction: record its notification (a repeat stops here), move its Order from awaiting payment to paid
/// if its Reservation had not ended when it was paid, and issue its Tickets (<see cref="OrderPaid"/>). After the
/// commit, the Buyer's open pages are told.
/// </summary>
public sealed partial class PixPayments(
    IPixNotificationLog notifications,
    IOrderRepository orders,
    DomainEventDispatcher domainEvents,
    IUnitOfWork unitOfWork,
    IOrderNotifier notifier,
    TimeProvider clock,
    ILogger<PixPayments> logger)
{
    /// <summary>True if this Pix paid its Order; false for a repeat, an unknown Charge, or a Pix too late.</summary>
    public async Task<bool> ApplyAsync(PixPayment pix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pix);

        var paid = await unitOfWork.InTransactionAsync(work => ApplyInTransactionAsync(pix, work), cancellationToken);
        if (paid is null)
        {
            return false;
        }

        await OrderUpdates.TellBuyerAsync(notifier, paid, logger);
        return true;
    }

    private async Task<Order?> ApplyInTransactionAsync(PixPayment pix, CancellationToken cancellationToken)
    {
        if (!await notifications.RecordAsync(pix, clock.GetUtcNow(), cancellationToken))
        {
            LogRepeated(logger, pix.EndToEndId, pix.Txid);
            return null;
        }

        if (Order.IdFromChargeTxid(pix.Txid) is not { } orderId
            || await orders.FindAsync(orderId, cancellationToken) is not { } order)
        {
            LogUnknownCharge(logger, pix.EndToEndId, pix.Txid);
            return null;
        }

        if (!await orders.MarkPaidAsync(order.Id, pix.PaidAt, cancellationToken))
        {
            // Expired or given up before the Pix: it is kept on record; the Devolução comes with issue #31.
            LogNotPayable(logger, order.Code, pix.EndToEndId, pix.Txid);
            return null;
        }

        order.MarkPaid(pix.PaidAt);
        await domainEvents.DispatchAsync(order.DomainEvents, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        LogPaid(logger, order.Code, pix.EndToEndId, pix.Txid);
        return order;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderCode} paid by Pix {EndToEndId} (txid {Txid})")]
    private static partial void LogPaid(ILogger logger, string orderCode, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pix {EndToEndId} (txid {Txid}) was already received; ignored")]
    private static partial void LogRepeated(ILogger logger, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pix {EndToEndId} paid txid {Txid}, which is no Order's")]
    private static partial void LogUnknownCharge(ILogger logger, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pix {EndToEndId} (txid {Txid}) arrived for Order {OrderCode}, which was no longer awaiting payment")]
    private static partial void LogNotPayable(ILogger logger, string orderCode, string endToEndId, string txid);
}
