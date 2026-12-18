namespace TicketGate.Api.IntegrationTests.Orders;

/// <summary>The JSON contract of <c>POST /api/orders</c>.</summary>
public sealed record PlaceOrderBody(Guid EventId, IReadOnlyList<PlaceOrderItemBody> Items);

public sealed record PlaceOrderItemBody(Guid TicketTypeId, int Quantity);

/// <summary>The JSON contract of an Order, as its Buyer sees it.</summary>
public sealed record OrderBody(
    Guid Id,
    string Code,
    string Status,
    Guid EventId,
    string EventName,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset EventStartsAt,
    IReadOnlyList<OrderItemBody> Items,
    decimal Total,
    DateTimeOffset ExpiresAt,
    OrderChargeBody? Charge,
    OrderRefundBody? Refund = null);

public sealed record OrderItemBody(Guid TicketTypeId, string TicketTypeName, decimal UnitPrice, int Quantity, decimal Subtotal);

public sealed record OrderChargeBody(string PixCopiaECola, DateTimeOffset ExpiresAt);

/// <summary>The Devolução of a Pix that arrived after the Order had ended.</summary>
public sealed record OrderRefundBody(decimal Amount, string Status, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt);

/// <summary>A refused Order's problem, with what the Buyer needs to adjust.</summary>
public sealed record OrderProblemBody(
    int Status,
    string Title,
    string Code,
    IReadOnlyList<RemainingStockBody>? Remaining,
    int? CanStillBuy);

/// <summary>The JSON contract of a Ticket in "Meus ingressos"; <see cref="QrCode"/> only while it is Valid; the Holder's CPF only masked.</summary>
public sealed record TicketBody(
    Guid Id,
    string OrderCode,
    Guid EventId,
    string EventName,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset EventStartsAt,
    string TicketTypeName,
    string Status,
    string? QrCode,
    string? HolderName,
    string? HolderCpf,
    DateTimeOffset? CheckedInAt,
    TicketCancellationBody? Cancellation = null,
    TicketRefundBody? Refund = null);

/// <summary>The latest Solicitação de Cancelamento of a Ticket, as its Buyer follows it.</summary>
public sealed record TicketCancellationBody(
    string Status, string? Reason, string? RefusalReason, DateTimeOffset RequestedAt, DateTimeOffset? DecidedAt);

/// <summary>The Devolução of a cancelled Ticket's price.</summary>
public sealed record TicketRefundBody(decimal Amount, string Status, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt);

public sealed record RemainingStockBody(Guid TicketTypeId, string Name, int Available);
