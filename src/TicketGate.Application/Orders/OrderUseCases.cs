using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Catalog;
using TicketGate.Application.Payments;
using TicketGate.Application.Refunds;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;

namespace TicketGate.Application.Orders;

/// <summary>A Buyer's request: units of Ticket Types of one Event.</summary>
public sealed record PlaceOrderCommand(Guid EventId, IReadOnlyList<PlaceOrderItem> Items, string? IdempotencyKey);

public sealed record PlaceOrderItem(Guid TicketTypeId, int Quantity);

/// <summary>The Order the Buyer should pay; <see cref="IsNew"/> is false when an existing one was handed back.</summary>
public sealed record PlacedOrder(OrderDetails Order, bool IsNew);

/// <summary>
/// Places an Order: it takes the stock (never more than there is), then the Gateway issues its Pix Charge.
/// A repeated request (same idempotency key) or a second attempt while one is awaiting payment gets the
/// existing Order back instead of a new one.
/// </summary>
public sealed partial class PlaceOrderHandler(
    IOrderRepository orders,
    IEventRepository events,
    IPixGateway pixGateway,
    OverdueOrderSettlement overdue,
    DomainEventDispatcher domainEvents,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider clock,
    IOptions<OrderOptions> options,
    ILogger<PlaceOrderHandler> logger) : ICommandHandler<PlaceOrderCommand, Result<PlacedOrder>>
{
    private const int CodeAttempts = 5;

    /// <summary>Overdue Orders one request settles to free stock: each one asks the Pix provider.</summary>
    private const int OverdueOrdersPerRequest = 10;

    public async Task<Result<PlacedOrder>> HandleAsync(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var buyerId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Buyer places Orders.");
        if (command.IdempotencyKey is { } key
            && await orders.FindByIdempotencyKeyAsync(buyerId, key, cancellationToken) is { } repeated)
        {
            // The same key for another Event is not a retry of that request: a client bug, not an Order to hand back.
            return repeated.EventId == command.EventId
                ? await ExistingAsync(repeated, cancellationToken)
                : OrderFailures.IdempotencyKeyReused;
        }

        var @event = await events.FindPublishedAsync(command.EventId, cancellationToken);
        if (@event is null)
        {
            return OrderFailures.EventNotFound;
        }

        var now = clock.GetUtcNow();
        if (await orders.FindAwaitingPaymentAsync(buyerId, @event.Id, cancellationToken) is { } pending)
        {
            if (!pending.IsChargeExpiredAt(now))
            {
                return await ExistingAsync(pending, cancellationToken);
            }

            // It can no longer be paid: settle it now, without waiting for the Reservation's margin, which would only
            // keep the Buyer from ordering again. Expired, it frees its stock and makes room for a new Order;
            // paid after all, it is what the Buyer gets back (not a second Charge). If the provider cannot be asked, it
            // cannot issue a new Charge either.
            switch (await overdue.SettleAsync(pending, cancellationToken))
            {
                case OverdueOutcome.Postponed:
                    return OrderFailures.PaymentUnavailable;
                case OverdueOutcome.Paid:
                    return await ExistingAsync((await orders.FindAsync(pending.Id, cancellationToken))!, cancellationToken);
            }
        }

        if (CheckCanPlace(@event, command, now) is { } refused)
        {
            return refused;
        }

        var owned = await orders.CountTicketsOwnedAsync(buyerId, @event.Id, cancellationToken);
        var canStillBuy = Math.Max(0, @event.PurchaseLimit - owned);
        if (command.Items.Sum(i => i.Quantity) > canStillBuy)
        {
            return OrderFailures.PurchaseLimitExceeded(@event.PurchaseLimit, canStillBuy);
        }

        var items = command.Items
            .Select(i => new OrderItemRequest(@event.TicketTypes.Single(t => t.Id == i.TicketTypeId), i.Quantity))
            .ToList();
        var settings = options.Value;
        var freedOverdue = false;
        var attempts = CodeAttempts;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            var order = Order.Place(
                buyerId, @event, items, OrderCode.New(), command.IdempotencyKey, now,
                now + settings.ChargeLifetime + settings.ReservationMargin);

            switch (await orders.PlaceAsync(order, cancellationToken))
            {
                case PlacementOutcome.Placed:
                    return await IssueChargeAsync(order, @event, now, cancellationToken);
                case PlacementOutcome.OutOfStock outOfStock:
                    // A Reservation that ended keeps its stock until its Order is settled: settle them, then try once more.
                    if (!freedOverdue)
                    {
                        freedOverdue = true;
                        switch (await FreeOverdueAsync(items, cancellationToken))
                        {
                            case FreedStock.Some:
                                attempts++; // Trying again is not for a code: it must not use one of their attempts.
                                continue;
                            case FreedStock.ProviderUnavailable:
                                return OrderFailures.PaymentUnavailable;
                        }
                    }

                    return OrderFailures.StockUnavailable(outOfStock.Remaining);
                case PlacementOutcome.PendingExists:
                case PlacementOutcome.DuplicateRequest:
                    // Another request of this Buyer got there first: hand its Order back. If it already ended (given up,
                    // expired) in between, try again.
                    var winner = await orders.FindByIdempotencyKeyAsync(buyerId, command.IdempotencyKey ?? "", cancellationToken)
                        ?? await orders.FindAwaitingPaymentAsync(buyerId, @event.Id, cancellationToken);
                    if (winner is not null)
                    {
                        return await ExistingAsync(winner, cancellationToken);
                    }

                    continue;
                case PlacementOutcome.CodeTaken:
                    continue;
            }
        }

        throw new InvalidOperationException($"No free Order code after {CodeAttempts} attempts.");
    }

    private enum FreedStock
    {
        None,
        Some,
        ProviderUnavailable,
    }

    /// <summary>
    /// Settles up to <see cref="OverdueOrdersPerRequest"/> overdue Orders reserving these Ticket Types (the oldest;
    /// the sweep takes care of the rest), stopping if the Pix provider cannot be asked.
    /// </summary>
    private async Task<FreedStock> FreeOverdueAsync(IReadOnlyList<OrderItemRequest> items, CancellationToken cancellationToken)
    {
        var reserving = await orders.ListOverdueReservingAsync(
            [.. items.Select(i => i.TicketType.Id)], clock.GetUtcNow(), OverdueOrdersPerRequest, cancellationToken);
        var freed = FreedStock.None;
        foreach (var order in reserving)
        {
            switch (await overdue.SettleAsync(order, cancellationToken))
            {
                case OverdueOutcome.Expired:
                    freed = FreedStock.Some;
                    break;
                case OverdueOutcome.Postponed:
                    return freed == FreedStock.Some ? freed : FreedStock.ProviderUnavailable;
            }
        }

        return freed;
    }

    /// <summary>
    /// The stock is reserved; now the Charge, and the Reservation ends a margin after it: then the Order is placed for
    /// good, and the Buyer hears of it. If the Gateway cannot
    /// issue it, the Order is dropped so its stock goes back on sale at once, and the Buyer can try again; the Charge
    /// may exist anyway (a timeout after the Gateway created it), so it is removed too.
    /// </summary>
    private async Task<Result<PlacedOrder>> IssueChargeAsync(
        Order order, Event @event, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            var charge = await pixGateway.CreateChargeAsync(
                new PixChargeRequest(order.ChargeTxid, order.Total.Amount, options.Value.ChargeLifetime, $"Pedido {order.Code}"),
                cancellationToken);
            order.AttachCharge(charge.PixCopiaECola, charge.ExpiresAt, options.Value.ReservationMargin, now);
        }
        catch (PixGatewayUnavailableException exception)
        {
            LogChargeFailed(logger, exception, order.Code, order.ChargeTxid);
            await orders.CancelAsync(order.Id, now, CancellationToken.None);
            try
            {
                await pixGateway.RemoveChargeAsync(order.ChargeTxid, CancellationToken.None);
            }
            catch (PixGatewayUnavailableException)
            {
                // Still down: a Pix paid for this Charge will be refunded (Devolução).
            }

            return OrderFailures.PaymentUnavailable;
        }

        // Placed for good (OrderPlaced) with its Charge, in one transaction; given up meanwhile, it is not.
        var placed = await unitOfWork.InTransactionAsync(
            async token =>
            {
                if (!await orders.SaveChargeAsync(order, token))
                {
                    return false;
                }

                await domainEvents.DispatchAsync(order.DomainEvents, token);
                await unitOfWork.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
        if (placed)
        {
            LogPlaced(logger, order.Code, order.ChargeTxid);
        }

        return new PlacedOrder(OrderDetails.From(order, @event, now), IsNew: true);
    }

    private async Task<Result<PlacedOrder>> ExistingAsync(Order order, CancellationToken cancellationToken)
    {
        var @event = await events.FindAsync(order.EventId, cancellationToken)
            ?? throw new InvalidOperationException($"The Event of Order {order.Code} is gone.");
        return new PlacedOrder(OrderDetails.From(order, @event, clock.GetUtcNow()), IsNew: false);
    }

    /// <summary>Why this request cannot be placed now (sales window, items), or null.</summary>
    private static Failure? CheckCanPlace(Event @event, PlaceOrderCommand command, DateTimeOffset now)
    {
        switch (@event.SalesStatusAt(now))
        {
            case SalesStatus.NotYetOpen:
                return OrderFailures.SalesNotOpen;
            case SalesStatus.Closed:
                return OrderFailures.SalesClosed;
        }

        if (command.Items.Count == 0)
        {
            return OrderFailures.Invalid("Items", "Escolha ao menos um tipo de ingresso.");
        }

        for (var i = 0; i < command.Items.Count; i++)
        {
            var item = command.Items[i];
            if (@event.TicketTypes.All(t => t.Id != item.TicketTypeId))
            {
                return OrderFailures.Invalid($"Items[{i}].TicketTypeId", "Esse tipo de ingresso não é deste evento.");
            }

            if (item.Quantity < 1)
            {
                return OrderFailures.Invalid($"Items[{i}].Quantity", "Escolha pelo menos 1 ingresso.");
            }

            if (command.Items.Take(i).Any(previous => previous.TicketTypeId == item.TicketTypeId))
            {
                return OrderFailures.Invalid($"Items[{i}].TicketTypeId", "Cada tipo de ingresso aparece uma vez no pedido.");
            }
        }

        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Pix gateway could not issue the Charge of Order {OrderCode} (txid {Txid}); the Order was dropped")]
    private static partial void LogChargeFailed(ILogger logger, Exception exception, string orderCode, string txid);

    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderCode} placed, with Charge {Txid}")]
    private static partial void LogPlaced(ILogger logger, string orderCode, string txid);
}

public sealed record GetOrderQuery(Guid OrderId);

/// <summary>One of the signed-in Buyer's Orders; another Buyer's is not found (null).</summary>
public sealed class GetOrderHandler(
    IOrderRepository orders, IEventRepository events, IRefundRepository refunds, ICurrentUser currentUser, TimeProvider clock)
    : IQueryHandler<GetOrderQuery, OrderDetails?>
{
    public async Task<OrderDetails?> HandleAsync(GetOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (currentUser.Id is not { } buyerId
            || await orders.FindForBuyerAsync(query.OrderId, buyerId, cancellationToken) is not { } order
            || await events.FindAsync(order.EventId, cancellationToken) is not { } @event)
        {
            return null;
        }

        var refund = await refunds.FindLatePixRefundAsync(order.Id, cancellationToken);
        return OrderDetails.From(order, @event, clock.GetUtcNow(), refund);
    }
}

public sealed record CancelOrderCommand(Guid OrderId);

/// <summary>
/// The Buyer gives up an Order awaiting payment: it is cancelled and its stock goes back on sale, then its Charge
/// is removed at the Gateway so it cannot be paid. A Pix that still arrives is refunded (Devolução).
/// </summary>
public sealed partial class CancelOrderHandler(
    IOrderRepository orders,
    IEventRepository events,
    IPixGateway pixGateway,
    ICurrentUser currentUser,
    TimeProvider clock,
    ILogger<CancelOrderHandler> logger) : ICommandHandler<CancelOrderCommand, Result<OrderDetails>>
{
    public async Task<Result<OrderDetails>> HandleAsync(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var buyerId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Buyer cancels Orders.");
        if (await orders.FindForBuyerAsync(command.OrderId, buyerId, cancellationToken) is null)
        {
            return OrderFailures.OrderNotFound;
        }

        var now = clock.GetUtcNow();
        if (!await orders.CancelAsync(command.OrderId, now, cancellationToken))
        {
            return OrderFailures.NotAwaitingPayment;
        }

        var cancelled = (await orders.FindForBuyerAsync(command.OrderId, buyerId, cancellationToken))!;
        try
        {
            await pixGateway.RemoveChargeAsync(cancelled.ChargeTxid, cancellationToken);
        }
        catch (PixGatewayUnavailableException exception)
        {
            LogRemovalFailed(logger, exception, cancelled.Code, cancelled.ChargeTxid);
        }

        var @event = await events.FindAsync(cancelled.EventId, cancellationToken)
            ?? throw new InvalidOperationException($"The Event of Order {cancelled.Code} is gone.");
        return OrderDetails.From(cancelled, @event, now);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Charge of cancelled Order {OrderCode} (txid {Txid}) could not be removed at the Pix gateway")]
    private static partial void LogRemovalFailed(ILogger logger, Exception exception, string orderCode, string txid);
}

/// <summary>The expected refusals of the Order use cases, with what the Buyer needs to adjust.</summary>
internal static class OrderFailures
{
    public static readonly Failure EventNotFound = new(FailureKind.NotFound, "EventNotFound", "Evento não encontrado.");

    public static readonly Failure OrderNotFound = new(FailureKind.NotFound, "OrderNotFound", "Pedido não encontrado.");

    public static readonly Failure SalesNotOpen =
        new(FailureKind.Conflict, "SalesNotOpen", "As vendas deste evento ainda não abriram.");

    public static readonly Failure SalesClosed = new(FailureKind.Conflict, "SalesClosed", "As vendas deste evento foram encerradas.");

    public static readonly Failure NotAwaitingPayment =
        new(FailureKind.Conflict, "OrderNotAwaitingPayment", "Este pedido não está mais aguardando pagamento.");

    public static readonly Failure IdempotencyKeyReused = new(
        FailureKind.Conflict, "IdempotencyKeyReused", "Essa chave de idempotência já foi usada em um pedido de outro evento.");

    public static readonly Failure PaymentUnavailable =
        new(FailureKind.Unavailable, "PaymentUnavailable", "O Pix está indisponível agora. Tente de novo em instantes.");

    public static Failure Invalid(string field, string message) => new(FailureKind.Validation, "InvalidOrder", message, field);

    public static Failure StockUnavailable(IReadOnlyList<RemainingStock> remaining) =>
        new(FailureKind.Conflict, "StockUnavailable", "Não há ingressos suficientes para essa quantidade.")
        {
            Data = new Dictionary<string, object?> { ["remaining"] = remaining },
        };

    public static Failure PurchaseLimitExceeded(int limit, int canStillBuy) =>
        new(
            FailureKind.Unprocessable,
            "PurchaseLimitExceeded",
            canStillBuy == 0
                ? $"Você já tem {limit} ingressos deste evento, o limite por pessoa."
                : $"O limite é de {limit} ingressos por pessoa; você ainda pode comprar {canStillBuy}.")
        {
            Data = new Dictionary<string, object?> { ["canStillBuy"] = canStillBuy },
        };
}
