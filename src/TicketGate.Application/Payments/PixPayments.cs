using Microsoft.Extensions.Logging;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Orders;
using TicketGate.Application.Refunds;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;

namespace TicketGate.Application.Payments;

/// <summary>What a Pix did once applied.</summary>
public enum PixOutcome
{
    /// <summary>It paid its Order, whose Tickets were issued.</summary>
    Paid,

    /// <summary>
    /// It came after its Order's Reservation had ended, though nothing had recorded that yet: the Order expired with
    /// it (its stock back on sale) and the Pix is given back.
    /// </summary>
    ExpiredAndRefunded,

    /// <summary>Its Order had already ended (expired, given up): the Pix is given back.</summary>
    Refunded,

    /// <summary>Nothing: a repeat of a Pix already applied, or a Pix for a Charge that is no Order's.</summary>
    Ignored,
}

/// <summary>
/// Applies a Pix the provider received, however the platform heard of it (its webhook, or asking for the Charge).
/// In one transaction: record its notification (a repeat stops here), then either move its Order from awaiting
/// payment to paid, if its Reservation had not ended when it was paid, and issue its Tickets
/// (<see cref="OrderPaid"/>); or, as the Order had ended, record a Devolução of the whole Pix (<see cref="Refund"/>),
/// expiring the Order first if nothing had yet. After the commit, the Devolução is asked of the provider and the
/// Buyer's open pages are told.
/// </summary>
public sealed partial class PixPayments(
    IPixNotificationLog notifications,
    IOrderRepository orders,
    IRefundRepository refunds,
    RefundRequests refundRequests,
    DomainEventDispatcher domainEvents,
    IUnitOfWork unitOfWork,
    IOrderNotifier notifier,
    TimeProvider clock,
    ILogger<PixPayments> logger)
{
    public async Task<PixOutcome> ApplyAsync(PixPayment pix, PixSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pix);

        var applied = await unitOfWork.InTransactionAsync(work => ApplyInTransactionAsync(pix, source, work), cancellationToken);
        if (applied.Refund is { } refund)
        {
            await refundRequests.SendAsync(refund, cancellationToken);
        }

        if (applied.Order is { } order)
        {
            await OrderUpdates.TellBuyerAsync(notifier, order, logger);
        }

        return applied.Outcome;
    }

    private async Task<Applied> ApplyInTransactionAsync(
        PixPayment pix, PixSource source, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (!await notifications.RecordAsync(pix, now, source, cancellationToken))
        {
            LogRepeated(logger, pix.EndToEndId, pix.Txid);
            return Applied.Nothing;
        }

        if (Order.IdFromChargeTxid(pix.Txid) is not { } orderId
            || await orders.FindAsync(orderId, cancellationToken) is not { } order)
        {
            LogUnknownCharge(logger, pix.EndToEndId, pix.Txid);
            return Applied.Nothing;
        }

        if (await orders.MarkPaidAsync(order.Id, pix.PaidAt, pix.EndToEndId, now, cancellationToken))
        {
            order.MarkPaid(pix.PaidAt);
            await domainEvents.DispatchAsync(order.DomainEvents, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            LogPaid(logger, order.Code, pix.EndToEndId, pix.Txid);
            return new Applied(PixOutcome.Paid, order, null);
        }

        // Too late to pay it. Still awaiting payment, its Reservation ended before this Pix: it expires now.
        var expired = order.Status == OrderStatus.AwaitingPayment && await orders.ExpireAsync(order.Id, now, cancellationToken);
        if (expired)
        {
            order.Expire(now);
            await domainEvents.DispatchAsync(order.DomainEvents, cancellationToken);
        }

        var refund = Refund.OfLatePix(order, pix.EndToEndId, pix.Amount, now);
        refunds.Add(refund);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        LogLate(logger, order.Code, pix.EndToEndId, pix.Txid);
        return new Applied(expired ? PixOutcome.ExpiredAndRefunded : PixOutcome.Refunded, order, refund);
    }

    private sealed record Applied(PixOutcome Outcome, Order? Order, Refund? Refund)
    {
        public static readonly Applied Nothing = new(PixOutcome.Ignored, null, null);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderCode} paid by Pix {EndToEndId} (txid {Txid})")]
    private static partial void LogPaid(ILogger logger, string orderCode, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pix {EndToEndId} (txid {Txid}) was already received; ignored")]
    private static partial void LogRepeated(ILogger logger, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pix {EndToEndId} paid txid {Txid}, which is no Order's")]
    private static partial void LogUnknownCharge(ILogger logger, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pix {EndToEndId} (txid {Txid}) arrived for Order {OrderCode} after it ended; it is given back")]
    private static partial void LogLate(ILogger logger, string orderCode, string endToEndId, string txid);
}
