using Microsoft.Extensions.Logging;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Orders;
using TicketGate.Application.Payments;
using TicketGate.Domain.Refunds;

namespace TicketGate.Application.Refunds;

/// <summary>Port: Devoluções. Status changes are conditional UPDATEs: only one caller moves each.</summary>
public interface IRefundRepository
{
    /// <summary>Tracks the new Refund; saved by the unit of work, with whatever made it due.</summary>
    void Add(Refund refund);

    Task<Refund?> FindAsync(Guid refundId, CancellationToken cancellationToken);

    /// <summary>The Order's latest Refund of a late Pix (the whole Pix given back), if any.</summary>
    Task<Refund?> FindLatePixRefundAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>The Refunds of these cancelled Tickets (one each at most).</summary>
    Task<IReadOnlyList<Refund>> ListForTicketsAsync(IReadOnlyCollection<Guid> ticketIds, CancellationToken cancellationToken);

    /// <summary>Refunds still requested, asked for at or before <paramref name="requestedBy"/>, oldest first.</summary>
    Task<IReadOnlyList<Refund>> ListRequestedAsync(DateTimeOffset requestedBy, int limit, CancellationToken cancellationToken);

    /// <summary>Requested → Completed at <paramref name="completedAt"/>; false if it was no longer requested.</summary>
    Task<bool> CompleteAsync(Guid refundId, DateTimeOffset completedAt, CancellationToken cancellationToken);

    /// <summary>Requested → Failed; false if it was no longer requested.</summary>
    Task<bool> FailAsync(Guid refundId, CancellationToken cancellationToken);
}

/// <summary>
/// Asks the Pix provider for a Refund already recorded, and records what it answers: given back at once
/// (Completed), turned down (Failed), or processing (it stays Requested until the provider's webhook, or the refund
/// sweep, says it was done). If the provider cannot be reached, the refund sweep asks again later.
/// </summary>
public sealed partial class RefundRequests(
    IRefundRepository refunds,
    IPixGateway pixGateway,
    DomainEventDispatcher domainEvents,
    IUnitOfWork unitOfWork,
    IOrderNotifier notifier,
    TimeProvider clock,
    ILogger<RefundRequests> logger)
{
    /// <summary>Sends <paramref name="refund"/> to the provider; what it became, or null if the provider is down.</summary>
    public async Task<PixRefundStatus?> SendAsync(Refund refund, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refund);

        PixRefundState state;
        try
        {
            state = await pixGateway.RequestRefundAsync(
                new PixRefundRequest(refund.EndToEndId, refund.ProviderId, refund.Amount.Amount), cancellationToken);
        }
        catch (PixGatewayUnavailableException exception)
        {
            LogNotSent(logger, exception, refund.Id);
            return null;
        }

        await RecordAsync(refund, state, cancellationToken);
        return state.Status;
    }

    /// <summary>Records what the provider says of <paramref name="refund"/>, telling the Buyer if it changed.</summary>
    public async Task<bool> RecordAsync(Refund refund, PixRefundState state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refund);
        ArgumentNullException.ThrowIfNull(state);

        var changed = state.Status switch
        {
            PixRefundStatus.Completed => await CompleteAsync(refund.Id, state.CompletedAt ?? clock.GetUtcNow(), cancellationToken),
            PixRefundStatus.Refused => await refunds.FailAsync(refund.Id, cancellationToken),
            _ => false,
        };
        if (changed)
        {
            if (state.Status == PixRefundStatus.Refused)
            {
                LogRefused(logger, refund.Id, refund.EndToEndId);
            }

            await OrderUpdates.TellBuyerAsync(notifier, refund.BuyerId, refund.OrderId, logger);
        }

        return changed;
    }

    /// <summary>
    /// Requested → Completed and <see cref="RefundCompleted"/> dispatched (the Buyer's e-mail), in one transaction;
    /// false if it was no longer requested.
    /// </summary>
    private Task<bool> CompleteAsync(Guid refundId, DateTimeOffset completedAt, CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(
            async token =>
            {
                // Read inside the work: a replayed transaction starts from what the database says.
                if (await refunds.FindAsync(refundId, token) is not { } refund
                    || !await refunds.CompleteAsync(refundId, completedAt, token))
                {
                    return false;
                }

                refund.Complete(completedAt);
                await domainEvents.DispatchAsync(refund.DomainEvents, token);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);

    /// <summary>The provider says it gave the Refund back: Completed, once however often it says so.</summary>
    public async Task CompleteAsync(PixRefundNotice notice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notice);

        if (Refund.IdFromProviderId(notice.RefundId) is not { } id
            || await refunds.FindAsync(id, cancellationToken) is not { } refund
            || refund.EndToEndId != notice.EndToEndId)
        {
            LogUnknownRefund(logger, notice.RefundId, notice.EndToEndId);
            return;
        }

        await RecordAsync(refund, new PixRefundState(notice.RefundId, PixRefundStatus.Completed, notice.CompletedAt), cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refund {RefundId} could not be sent to the Pix gateway; the refund sweep will")]
    private static partial void LogNotSent(ILogger logger, Exception exception, Guid refundId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The Pix gateway turned down Refund {RefundId} of Pix {EndToEndId}")]
    private static partial void LogRefused(ILogger logger, Guid refundId, string endToEndId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Pix gateway reported Devolução {ProviderRefundId} of Pix {EndToEndId}, which is no Refund of ours")]
    private static partial void LogUnknownRefund(ILogger logger, string providerRefundId, string endToEndId);
}
