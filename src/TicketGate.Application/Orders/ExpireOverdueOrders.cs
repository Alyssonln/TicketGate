using Microsoft.Extensions.Logging;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Payments;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Orders;

/// <summary>What became of an Order awaiting payment whose Reservation ended.</summary>
public enum OverdueOutcome
{
    /// <summary>Its Charge was never paid: Expired, and its stock is back on sale.</summary>
    Expired,

    /// <summary>Its Charge had been paid in time though no webhook said so: Paid, with its Tickets.</summary>
    Paid,

    /// <summary>The Pix provider could not be asked; it stays as it is until the next try.</summary>
    Postponed,

    /// <summary>Something else (a webhook, another sweep, the Buyer) ended it first.</summary>
    AlreadyEnded,
}

/// <summary>
/// Settles an Order awaiting payment whose Reservation ended, or whose Charge expired and whose Buyer is ordering
/// again. The provider is asked first, so a Pix whose webhook
/// was lost still pays it (through <see cref="PixPayments"/>, so a late webhook is a repeat); otherwise it expires
/// and its stock goes back on sale. Both are conditional transitions: whichever of them, a webhook or another sweep
/// gets there first wins, and only the winner moves stock.
/// </summary>
public sealed partial class OverdueOrderSettlement(
    IOrderRepository orders,
    IPixGateway pixGateway,
    PixPayments payments,
    DomainEventDispatcher domainEvents,
    IUnitOfWork unitOfWork,
    IOrderNotifier notifier,
    TimeProvider clock,
    ILogger<OverdueOrderSettlement> logger)
{
    public async Task<OverdueOutcome> SettleAsync(Order order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);

        PixChargeState? charge;
        try
        {
            charge = await pixGateway.GetChargeAsync(order.ChargeTxid, cancellationToken);
        }
        catch (PixGatewayUnavailableException exception)
        {
            LogPostponed(logger, exception, order.Code, order.ChargeTxid);
            return OverdueOutcome.Postponed;
        }

        // Only a concluded Charge has been paid (CONCLUIDA); its Pix are applied as its webhook would have.
        var paidPix = charge is { Status: PixChargeStatus.Completed } ? charge.Payments : [];
        foreach (var pix in paidPix)
        {
            switch (await payments.ApplyAsync(pix, PixSource.Reconciliation, cancellationToken))
            {
                case PixOutcome.Paid:
                    LogReconciled(logger, order.Code, pix.EndToEndId, pix.Txid);
                    return OverdueOutcome.Paid;
                case PixOutcome.ExpiredAndRefunded:
                    // Paid too late: it expired the Order itself, and is given back.
                    return OverdueOutcome.Expired;
            }
        }

        var expired = await unitOfWork.InTransactionAsync(
            async token =>
            {
                // Read inside the work: a replayed transaction starts from what the database says.
                var now = clock.GetUtcNow();
                var current = await orders.FindAsync(order.Id, token);
                if (current is null || !await orders.ExpireAsync(order.Id, now, token))
                {
                    return false;
                }

                current.Expire(now);
                await domainEvents.DispatchAsync(current.DomainEvents, token);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
        if (!expired)
        {
            return OverdueOutcome.AlreadyEnded;
        }

        LogExpired(logger, order.Code, order.ChargeTxid);
        await OrderUpdates.TellBuyerAsync(notifier, order, logger);
        return OverdueOutcome.Expired;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderCode} (txid {Txid}) expired; its Tickets are back on sale")]
    private static partial void LogExpired(ILogger logger, string orderCode, string txid);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Order {OrderCode} was paid by Pix {EndToEndId} (txid {Txid}), whose webhook never arrived")]
    private static partial void LogReconciled(ILogger logger, string orderCode, string endToEndId, string txid);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Pix gateway could not be asked about overdue Order {OrderCode} (txid {Txid}); it waits for the next sweep")]
    private static partial void LogPostponed(ILogger logger, Exception exception, string orderCode, string txid);
}

public sealed record ExpireOverdueOrdersCommand;

/// <summary>
/// How many overdue Orders one sweep expired or found paid. <see cref="ProviderUnavailable"/>: it stopped because the
/// Pix provider could not be asked, leaving the rest for the next sweep.
/// </summary>
public sealed record ExpirySweepResult(int Expired, int Paid, bool ProviderUnavailable);

/// <summary>
/// The expiry sweep: settles every Order awaiting payment whose Reservation ended (<see cref="OverdueOrderSettlement"/>).
/// Safe to run anywhere and at any time, several at once included: a background service in development, a
/// scheduled Job in production (ADR 0004).
/// </summary>
public sealed class ExpireOverdueOrdersHandler(IOrderRepository orders, OverdueOrderSettlement overdue, TimeProvider clock)
    : ICommandHandler<ExpireOverdueOrdersCommand, ExpirySweepResult>
{
    /// <summary>Orders settled per round: each asks the provider, so a long backlog is worked through in rounds.</summary>
    public const int BatchSize = 100;

    public async Task<ExpirySweepResult> HandleAsync(ExpireOverdueOrdersCommand command, CancellationToken cancellationToken)
    {
        var (expired, paid) = (0, 0);
        while (true)
        {
            var batch = await orders.ListOverdueAsync(clock.GetUtcNow(), BatchSize, cancellationToken);
            if (batch.Count == 0)
            {
                return new ExpirySweepResult(expired, paid, ProviderUnavailable: false);
            }

            foreach (var order in batch)
            {
                switch (await overdue.SettleAsync(order, cancellationToken))
                {
                    case OverdueOutcome.Expired:
                        expired++;
                        break;
                    case OverdueOutcome.Paid:
                        paid++;
                        break;
                    case OverdueOutcome.Postponed:
                        // The provider cannot be asked: the rest would only wait for it too. The next sweep goes on.
                        return new ExpirySweepResult(expired, paid, ProviderUnavailable: true);
                }
            }
        }
    }
}
