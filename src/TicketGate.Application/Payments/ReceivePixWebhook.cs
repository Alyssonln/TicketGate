using Microsoft.Extensions.Logging;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Orders;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Payments;

/// <summary>The provider's webhook as it arrived: the raw body and the headers that vouch for it.</summary>
public sealed record ReceivePixWebhookCommand(string Body, string? Timestamp, string? Signature);

/// <summary>
/// The provider says Charges were paid. Each Pix, in one transaction: record its notification (a repeat stops
/// here), move its Order from awaiting payment to paid if its Reservation had not ended, and issue its Tickets
/// (<see cref="OrderPaid"/>). After the commit, the Buyer's open pages are told. A failure throws, so the
/// provider gets a 5xx and tries again.
/// </summary>
public sealed partial class ReceivePixWebhookHandler(
    IPixWebhookReader reader,
    IPixNotificationLog notifications,
    IOrderRepository orders,
    DomainEventDispatcher domainEvents,
    IUnitOfWork unitOfWork,
    IOrderNotifier notifier,
    TimeProvider clock,
    ILogger<ReceivePixWebhookHandler> logger) : ICommandHandler<ReceivePixWebhookCommand, Result>
{
    public async Task<Result> HandleAsync(ReceivePixWebhookCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        switch (reader.Read(command.Body, command.Timestamp, command.Signature))
        {
            case PixWebhookReading.Payments payments:
                foreach (var pix in payments.Pix)
                {
                    var paid = await unitOfWork.InTransactionAsync(work => ApplyAsync(pix, work), cancellationToken);
                    if (paid is not null)
                    {
                        await NotifyBuyerAsync(paid);
                    }
                }

                return Result.Success();
            case PixWebhookReading.Malformed:
                return Result.Fail(PaymentFailures.Malformed);
            default:
                return Result.Fail(PaymentFailures.NotAuthentic);
        }
    }

    /// <summary>The Order this Pix paid, or null when it paid nothing (a repeat, an unknown Charge, too late).</summary>
    private async Task<Order?> ApplyAsync(PixPayment pix, CancellationToken cancellationToken)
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

    /// <summary>Best effort: the payment is committed; a page that misses this finds out by polling.</summary>
    private async Task NotifyBuyerAsync(Order order)
    {
        try
        {
            await notifier.OrderChangedAsync(order.BuyerId, order.Id, CancellationToken.None);
        }
#pragma warning disable CA1031 // Whatever went wrong, the payment stands and the provider must get its 200.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogNotifyFailed(logger, exception, order.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderCode} paid by Pix {EndToEndId} (txid {Txid})")]
    private static partial void LogPaid(ILogger logger, string orderCode, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pix {EndToEndId} (txid {Txid}) was already received; ignored")]
    private static partial void LogRepeated(ILogger logger, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pix {EndToEndId} paid txid {Txid}, which is no Order's")]
    private static partial void LogUnknownCharge(ILogger logger, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pix {EndToEndId} (txid {Txid}) arrived for Order {OrderCode}, which was no longer awaiting payment")]
    private static partial void LogNotPayable(ILogger logger, string orderCode, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Buyer of paid Order {OrderCode} could not be told in real time")]
    private static partial void LogNotifyFailed(ILogger logger, Exception exception, string orderCode);
}

internal static class PaymentFailures
{
    public static readonly Failure NotAuthentic =
        new(FailureKind.Unauthorized, "WebhookNotAuthentic", "Assinatura do webhook ausente, inválida ou expirada.");

    public static readonly Failure Malformed =
        new(FailureKind.Validation, "WebhookMalformed", "O corpo do webhook não está no formato esperado.");
}
