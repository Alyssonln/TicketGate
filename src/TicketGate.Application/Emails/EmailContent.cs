using TicketGate.Domain.Refunds;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Emails;

/// <summary>
/// What one e-mail says, for its template: never a Ticket's QR (a forwarded e-mail must not get anyone in), always the
/// link to "Meus ingressos". <see cref="Subject"/> is the subject line, in pt-BR.
/// </summary>
public abstract record EmailContent(string BuyerName, Uri MyTicketsUrl)
{
    public abstract string Subject { get; }
}

/// <summary>When and where an Event happens, as an e-mail shows it (in the Event's own time zone).</summary>
public sealed record EmailEvent(string Name, string Venue, string City, string State, DateTimeOffset StartsAt, string TimeZoneId);

public sealed record EmailOrderItem(string TicketTypeName, int Quantity, decimal UnitPrice);

/// <summary>The Order is placed: its Tickets are reserved until <see cref="PayBy"/>, waiting for the Pix.</summary>
public sealed record OrderPlacedEmail(
    string BuyerName,
    Uri MyTicketsUrl,
    string OrderCode,
    EmailEvent Event,
    IReadOnlyList<EmailOrderItem> Items,
    decimal Total,
    DateTimeOffset PayBy,
    Uri OrderUrl) : EmailContent(BuyerName, MyTicketsUrl)
{
    public override string Subject => $"Pedido {OrderCode} criado: pague o Pix para garantir seus ingressos";
}

/// <summary>The Pix arrived: the Order is paid and its Tickets are issued.</summary>
public sealed record OrderPaidEmail(
    string BuyerName,
    Uri MyTicketsUrl,
    string OrderCode,
    EmailEvent Event,
    IReadOnlyList<EmailOrderItem> Items,
    decimal Total) : EmailContent(BuyerName, MyTicketsUrl)
{
    public override string Subject => $"Pagamento confirmado: seus ingressos do pedido {OrderCode}";
}

/// <summary>The Reservation ended without payment.</summary>
public sealed record OrderExpiredEmail(
    string BuyerName,
    Uri MyTicketsUrl,
    string OrderCode,
    EmailEvent Event,
    Uri EventUrl) : EmailContent(BuyerName, MyTicketsUrl)
{
    public override string Subject => $"Pedido {OrderCode} expirou: o pagamento não chegou a tempo";
}

/// <summary>A Devolução reached the Buyer.</summary>
public sealed record RefundCompletedEmail(
    string BuyerName,
    Uri MyTicketsUrl,
    string OrderCode,
    string EventName,
    decimal Amount,
    RefundReason Reason,
    DateTimeOffset CompletedAt) : EmailContent(BuyerName, MyTicketsUrl)
{
    public override string Subject => $"Devolução concluída: pedido {OrderCode}";
}

/// <summary>
/// A Solicitação de Cancelamento was decided (<see cref="Decision"/>). Approved: the Ticket is cancelled and
/// <see cref="RefundAmount"/> is on its way back. Refused: the Ticket is valid again, and <see cref="RefusalReason"/>
/// says why.
/// </summary>
public sealed record CancellationDecidedEmail(
    string BuyerName,
    Uri MyTicketsUrl,
    string OrderCode,
    EmailEvent Event,
    string TicketTypeName,
    CancellationRequestStatus Decision,
    string? RefusalReason,
    decimal RefundAmount) : EmailContent(BuyerName, MyTicketsUrl)
{
    public bool Approved => Decision == CancellationRequestStatus.Approved;

    public override string Subject => Approved
        ? $"Cancelamento aprovado: ingresso do pedido {OrderCode}"
        : $"Cancelamento recusado: ingresso do pedido {OrderCode}";
}
