using TicketGate.Application.Abstractions;
using TicketGate.Application.Catalog;
using TicketGate.Application.Orders;
using TicketGate.Application.Tickets;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Emails;

/// <summary>"Pedido criado": what was reserved, until when, and where to pay.</summary>
public sealed class EmailWhenOrderPlaced(BuyerEmails emails, IEventRepository events)
    : IDomainEventHandler<OrderPlaced>
{
    public async Task HandleAsync(OrderPlaced domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var order = domainEvent.Order;
        var @event = await events.FindAsync(order.EventId, cancellationToken)
            ?? throw new InvalidOperationException($"The Event of Order {order.Code} is gone.");
        await emails.QueueAsync(
            EmailKind.OrderPlaced,
            order.Id,
            order.BuyerId,
            name => new OrderPlacedEmail(
                name,
                emails.Options.MyTicketsUrl,
                order.Code,
                BuyerEmails.Describe(@event),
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
    public async Task HandleAsync(OrderPaid domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var order = domainEvent.Order;
        var @event = await events.FindAsync(order.EventId, cancellationToken)
            ?? throw new InvalidOperationException($"The Event of Order {order.Code} is gone.");
        await emails.QueueAsync(
            EmailKind.OrderPaid,
            order.Id,
            order.BuyerId,
            name => new OrderPaidEmail(
                name,
                emails.Options.MyTicketsUrl,
                order.Code,
                BuyerEmails.Describe(@event),
                BuyerEmails.Items(order),
                order.Total.Amount),
            cancellationToken);
    }
}

/// <summary>"Pedido expirado": the Reservation ended, the Tickets are back on sale.</summary>
public sealed class EmailWhenOrderExpired(BuyerEmails emails, IEventRepository events) : IDomainEventHandler<OrderExpired>
{
    public async Task HandleAsync(OrderExpired domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var order = domainEvent.Order;
        var @event = await events.FindAsync(order.EventId, cancellationToken)
            ?? throw new InvalidOperationException($"The Event of Order {order.Code} is gone.");
        await emails.QueueAsync(
            EmailKind.OrderExpired,
            order.Id,
            order.BuyerId,
            name => new OrderExpiredEmail(
                name,
                emails.Options.MyTicketsUrl,
                order.Code,
                BuyerEmails.Describe(@event),
                emails.Options.EventUrl(@event.Id)),
            cancellationToken);
    }
}

/// <summary>"Devolução concluída": how much went back, for which Order, and why.</summary>
public sealed class EmailWhenRefundCompleted(BuyerEmails emails, IOrderRepository orders, IEventRepository events)
    : IDomainEventHandler<RefundCompleted>
{
    public async Task HandleAsync(RefundCompleted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var refund = domainEvent.Refund;
        var order = await orders.FindAsync(refund.OrderId, cancellationToken)
            ?? throw new InvalidOperationException($"The Order of Refund {refund.Id} is gone.");
        var @event = await events.FindAsync(order.EventId, cancellationToken)
            ?? throw new InvalidOperationException($"The Event of Order {order.Code} is gone.");
        await emails.QueueAsync(
            EmailKind.RefundCompleted,
            refund.Id,
            refund.BuyerId,
            name => new RefundCompletedEmail(
                name,
                emails.Options.MyTicketsUrl,
                order.Code,
                @event.Name,
                refund.Amount.Amount,
                refund.Reason,
                refund.CompletedAt!.Value),
            cancellationToken);
    }
}

/// <summary>"Cancelamento aprovado / recusado": what became of the Ticket, and why, or what goes back.</summary>
public sealed class EmailWhenCancellationDecided(
    BuyerEmails emails, ITicketRepository tickets, IOrderRepository orders, IEventRepository events)
    : IDomainEventHandler<CancellationRequestDecided>
{
    public async Task HandleAsync(CancellationRequestDecided domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var request = domainEvent.Request;
        var ticket = await tickets.FindAsync(request.TicketId, cancellationToken)
            ?? throw new InvalidOperationException($"The Ticket of cancellation request {request.Id} is gone.");
        var order = await orders.FindAsync(request.OrderId, cancellationToken)
            ?? throw new InvalidOperationException($"The Order of cancellation request {request.Id} is gone.");
        var @event = await events.FindAsync(request.EventId, cancellationToken)
            ?? throw new InvalidOperationException($"The Event of Order {order.Code} is gone.");
        var unitPrice = order.Items.Single(i => i.TicketTypeId == ticket.TicketTypeId).UnitPrice.Amount;
        await emails.QueueAsync(
            EmailKind.CancellationDecided,
            request.Id,
            request.BuyerId,
            name => new CancellationDecidedEmail(
                name,
                emails.Options.MyTicketsUrl,
                order.Code,
                BuyerEmails.Describe(@event),
                ticket.TicketTypeName,
                request.Status == CancellationRequestStatus.Approved,
                request.RefusalReason,
                unitPrice),
            cancellationToken);
    }
}
