using System.Globalization;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;
using TicketGate.Application.Auditing;
using TicketGate.Application.Payments;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Refunds;

namespace TicketGate.Application.Admin;

/// <summary>
/// What happened to an Order. The order of the values is also the order of entries at the same instant (a Pix is
/// heard of, then pays its Order, which issues its Tickets).
/// </summary>
public enum TimelineKind
{
    OrderPlaced,
    ChargeIssued,

    /// <summary>A Pix the provider's webhook told of.</summary>
    PixReceived,

    /// <summary>A Pix found by asking the provider for the Charge, its webhook having been lost.</summary>
    PixReconciled,

    Paid,
    TicketsIssued,

    /// <summary>A Pix heard of again (a webhook retried or repeated), which changed nothing.</summary>
    DuplicatePixIgnored,

    /// <summary>The Reservation ended without payment: at its end, whether or not the sweep has recorded it.</summary>
    Expired,

    Cancelled,
    RefundRequested,
    RefundCompleted,

    /// <summary>Something an Administrator did to the Order or one of its Tickets.</summary>
    AdminAction,
}

/// <summary>
/// One thing that happened, and when. <see cref="Detail"/> adds what the panel shows beside it (a Pix's end-to-end id
/// and amount, how many Tickets, the action an Administrator took); <see cref="ActorName"/> says which Administrator.
/// </summary>
public sealed record TimelineEntry(DateTimeOffset At, TimelineKind Kind, string? Detail, string? ActorName = null);

public sealed record AdminOrderItem(string TicketTypeName, decimal UnitPrice, int Quantity);

/// <summary>
/// An Order as the Administrator opens it: what was ordered, by whom, how it reads now (past its Reservation it is
/// Expired, swept or not), and its timeline, oldest first.
/// </summary>
public sealed record AdminOrderDetails(
    Guid Id,
    string Code,
    OrderStatus Status,
    Guid EventId,
    string EventName,
    string BuyerName,
    string BuyerEmail,
    IReadOnlyList<AdminOrderItem> Items,
    decimal Total,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<TimelineEntry> Timeline);

public sealed record GetAdminOrderQuery(Guid OrderId);

/// <summary>Any Buyer's Order with its timeline; null when there is no such Order.</summary>
public sealed class GetAdminOrderHandler(
    IAdminSalesReader reader, IAuditLog audit, IAccountService accounts, TimeProvider clock)
    : IQueryHandler<GetAdminOrderQuery, AdminOrderDetails?>
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<AdminOrderDetails?> HandleAsync(GetAdminOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (await reader.FindOrderAsync(query.OrderId, cancellationToken) is not { } facts)
        {
            return null;
        }

        var order = facts.Order;
        var status = order.StatusAt(clock.GetUtcNow());
        var timeline = Recorded(facts, status);
        timeline.AddRange(await AdminActionsAsync(facts, cancellationToken));

        return new AdminOrderDetails(
            order.Id,
            order.Code,
            status,
            order.EventId,
            facts.EventName,
            facts.Buyer.Name,
            facts.Buyer.Email,
            [.. order.Items.Select(i => new AdminOrderItem(i.TicketTypeName, i.UnitPrice.Amount, i.Quantity))],
            order.Total.Amount,
            order.CreatedAt,
            order.ExpiresAt,
            [.. timeline.OrderBy(e => e.At).ThenBy(e => e.Kind)]);
    }

    private static List<TimelineEntry> Recorded(AdminOrderFacts facts, OrderStatus status)
    {
        var order = facts.Order;
        var timeline = new List<TimelineEntry>
        {
            new(order.CreatedAt, TimelineKind.OrderPlaced, string.Join(", ", order.Items.Select(i => $"{i.Quantity} × {i.TicketTypeName}"))),
        };

        if (order.ChargeIssuedAt is { } chargeIssuedAt)
        {
            timeline.Add(new TimelineEntry(chargeIssuedAt, TimelineKind.ChargeIssued, null));
        }

        timeline.AddRange(facts.PixReceived.Select(p => new TimelineEntry(
            p.ReceivedAt,
            p.Source == PixSource.Reconciliation ? TimelineKind.PixReconciled : TimelineKind.PixReceived,
            $"Pix {p.EndToEndId} · {Brl(p.Amount)}")));
        timeline.AddRange(facts.PixRepeated.Select(p => new TimelineEntry(
            p.ReceivedAt,
            TimelineKind.DuplicatePixIgnored,
            p.Source == PixSource.Reconciliation ? $"Pix {p.EndToEndId}, já recebido (reconciliação)" : $"Pix {p.EndToEndId}, já recebido")));

        switch (status)
        {
            case OrderStatus.Paid:
                timeline.Add(new TimelineEntry(order.EndedAt ?? order.PaidAt!.Value, TimelineKind.Paid, null));
                break;
            case OrderStatus.Expired:
                timeline.Add(new TimelineEntry(order.ExpiresAt, TimelineKind.Expired, null));
                break;
            case OrderStatus.Cancelled:
                timeline.Add(new TimelineEntry(order.EndedAt ?? order.CreatedAt, TimelineKind.Cancelled, null));
                break;
        }

        if (facts.Tickets.Count > 0)
        {
            timeline.Add(new TimelineEntry(
                facts.Tickets.Min(t => t.IssuedAt),
                TimelineKind.TicketsIssued,
                facts.Tickets.Count == 1 ? "1 ingresso" : $"{facts.Tickets.Count} ingressos"));
        }

        foreach (var refund in facts.Refunds)
        {
            timeline.Add(new TimelineEntry(refund.RequestedAt, TimelineKind.RefundRequested, RefundDetail(refund)));
            if (refund.CompletedAt is { } completedAt)
            {
                timeline.Add(new TimelineEntry(completedAt, TimelineKind.RefundCompleted, Brl(refund.Amount.Amount)));
            }
        }

        return timeline;
    }

    /// <summary>What Administrators did to the Order or any of its Tickets, with who did it.</summary>
    private async Task<IEnumerable<TimelineEntry>> AdminActionsAsync(AdminOrderFacts facts, CancellationToken cancellationToken)
    {
        var entries = await audit.ListForAsync(
            [facts.Order.Id, .. facts.Tickets.Select(t => t.Id)], cancellationToken);

        var names = new Dictionary<Guid, string>();
        foreach (var actorId in entries.Select(e => e.ActorId).Distinct())
        {
            names[actorId] = (await accounts.FindAsync(actorId, cancellationToken))?.Name ?? "Conta removida";
        }

        return entries.Select(e => new TimelineEntry(
            e.At, TimelineKind.AdminAction, e.Detail is null ? e.Action : $"{e.Action}: {e.Detail}", names[e.ActorId]));
    }

    private static string RefundDetail(Refund refund) => refund.Reason switch
    {
        RefundReason.LatePix => $"{Brl(refund.Amount.Amount)}: o Pix chegou depois de o Pedido terminar",
        RefundReason.TicketCancelled => $"{Brl(refund.Amount.Amount)}: preço de um Ingresso cancelado",
        _ => Brl(refund.Amount.Amount),
    };

    private static string Brl(decimal amount) => amount.ToString("C", PtBr);
}
