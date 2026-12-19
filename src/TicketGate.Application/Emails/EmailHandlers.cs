using TicketGate.Application.Abstractions;
using TicketGate.Application.Catalog;
using TicketGate.Application.Orders;
using TicketGate.Application.Tickets;
using TicketGate.Domain.Events;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Emails;

// Each handler reads what its e-mail says inside `compose`: whatever goes wrong there is BuyerEmails' to absorb, so
// an e-mail that cannot be written never undoes the fact it tells of.

/// <summary>"Pedido criado": what was reserved, until when, and where to pay.</summary>
public sealed class EmailWhenOrderPlaced(BuyerEmails emails, IEventRepository events)
    : IDomainEventHandler<OrderPlaced>
{
    public Task HandleAsync(OrderPlaced domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var order = domainEvent.Order;
        return emails.QueueAsync(
            EmailKind.OrderPlaced,
            order.Id,
            order.BuyerId,
            async (name, token) => new OrderPlacedEmail(
                name,
                emails.Options.MyTicketsUrl,
                order.Code,
                BuyerEmails.Describe(await events.RequireAsync(order.EventId, token)),
                BuyerEmails.Items(order),
                order.Total.Amount,
                // The Charge's own expiry: the Reservation's margin after it is for a Pix already on its way.
                order.ChargeExpiresAt ?? order.ExpiresAt,
                emails.Options.OrderUrl(order.Id)),
            cancellationToken);
    }
}

/// <summary>"Pagamento confirmado": the Tickets are issued, in "Meus ingressos".</summary>
public sealed class EmailWhenOrderPaid(BuyerEmails emails, IEventRepository events) : IDomainEventHandler<OrderPaid>
{
    public Task HandleAsync(OrderPaid domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var order = domainEvent.Order;
        return emails.QueueAsync(
            EmailKind.OrderPaid,
            order.Id,
            order.BuyerId,
            async (name, token) => new OrderPaidEmail(
                name,
                emails.Options.MyTicketsUrl,
                order.Code,
                BuyerEmails.Describe(await events.RequireAsync(order.EventId, token)),
                BuyerEmails.Items(order),
                order.Total.Amount),
            cancellationToken);
    }
}

/// <summary>"Pedido expirado": the Reservation ended, the Tickets are back on sale.</summary>
public sealed class EmailWhenOrderExpired(BuyerEmails emails, IEventRepository events) : IDomainEventHandler<OrderExpired>
{
    public Task HandleAsync(OrderExpired domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var order = domainEvent.Order;
        return emails.QueueAsync(
            EmailKind.OrderExpired,
            order.Id,
            order.BuyerId,
            async (name, token) => new OrderExpiredEmail(
                name,
                emails.Options.MyTicketsUrl,
                order.Code,
                BuyerEmails.Describe(await events.RequireAsync(order.EventId, token)),
                emails.Options.EventUrl(order.EventId)),
            cancellationToken);
    }
}

/// <summary>"Devolução concluída": how much went back, for which Order, and why.</summary>
public sealed class EmailWhenRefundCompleted(BuyerEmails emails, IOrderRepository orders, IEventRepository events)
    : IDomainEventHandler<RefundCompleted>
{
    public Task HandleAsync(RefundCompleted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var refund = domainEvent.Refund;
        return emails.QueueAsync(
            EmailKind.RefundCompleted,
            refund.Id,
            refund.BuyerId,
            async (name, token) =>
            {
                var order = await orders.RequireAsync(refund.OrderId, token);
                var @event = await events.RequireAsync(order.EventId, token);
                return new RefundCompletedEmail(
                    name,
                    emails.Options.MyTicketsUrl,
                    order.Code,
                    @event.Name,
                    refund.Amount.Amount,
                    refund.Reason,
                    refund.CompletedAt!.Value);
            },
            cancellationToken);
    }
}

/// <summary>"Cancelamento aprovado / recusado": what became of the Ticket, and why, or what goes back.</summary>
public sealed class EmailWhenCancellationDecided(
    BuyerEmails emails, ITicketRepository tickets, IOrderRepository orders, IEventRepository events)
    : IDomainEventHandler<CancellationRequestDecided>
{
    public Task HandleAsync(CancellationRequestDecided domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var request = domainEvent.Request;
        return emails.QueueAsync(
            EmailKind.CancellationDecided,
            request.Id,
            request.BuyerId,
            async (name, token) =>
            {
                var ticket = await tickets.FindAsync(request.TicketId, token)
                    ?? throw new InvalidOperationException($"Ticket {request.TicketId} is gone.");
                var order = await orders.RequireAsync(request.OrderId, token);
                var @event = await events.RequireAsync(request.EventId, token);
                return new CancellationDecidedEmail(
                    name,
                    emails.Options.MyTicketsUrl,
                    order.Code,
                    BuyerEmails.Describe(@event),
                    ticket.TicketTypeName,
                    request.Status,
                    request.RefusalReason,
                    order.Items.Single(i => i.TicketTypeId == ticket.TicketTypeId).UnitPrice.Amount);
            },
            cancellationToken);
    }
}

/// <summary>What an e-mail cannot be written without.</summary>
internal static class EmailLookups
{
    public static async Task<Event> RequireAsync(this IEventRepository events, Guid eventId, CancellationToken cancellationToken) =>
        await events.FindAsync(eventId, cancellationToken)
            ?? throw new InvalidOperationException($"Event {eventId} is gone.");

    public static async Task<Order> RequireAsync(this IOrderRepository orders, Guid orderId, CancellationToken cancellationToken) =>
        await orders.FindAsync(orderId, cancellationToken)
            ?? throw new InvalidOperationException($"Order {orderId} is gone.");
}
