namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>The JSON contract of <c>GET /api/admin/events/{id}/sales</c>.</summary>
public sealed record EventSalesBody(
    Guid EventId,
    string EventName,
    string TimeZone,
    int Sold,
    int Reserved,
    int Available,
    decimal Revenue,
    IReadOnlyList<TicketTypeSalesBody> TicketTypes,
    IReadOnlyList<DailySalesBody> Daily);

public sealed record TicketTypeSalesBody(
    Guid Id, string Name, decimal Price, int Capacity, int Sold, int Reserved, int Available, decimal Revenue);

public sealed record DailySalesBody(DateOnly Date, int Tickets, decimal Revenue);

/// <summary>An Order in the Administrator's list.</summary>
public sealed record AdminOrderListItemBody(
    Guid Id,
    string Code,
    string Status,
    Guid EventId,
    string EventName,
    string BuyerName,
    string BuyerEmail,
    int Tickets,
    decimal Total,
    DateTimeOffset CreatedAt);

/// <summary>An Order as the Administrator opens it, with everything that happened to it.</summary>
public sealed record AdminOrderBody(
    Guid Id,
    string Code,
    string Status,
    Guid EventId,
    string EventName,
    string BuyerName,
    string BuyerEmail,
    IReadOnlyList<AdminOrderItemBody> Items,
    decimal Total,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<TimelineEntryBody> Timeline);

public sealed record AdminOrderItemBody(string TicketTypeName, decimal UnitPrice, int Quantity);

public sealed record TimelineEntryBody(DateTimeOffset At, string Kind, string? Detail, string? ActorName);

/// <summary>A Ticket found by the Administrator's search.</summary>
public sealed record AdminTicketBody(
    Guid Id,
    Guid OrderId,
    string OrderCode,
    string EventName,
    string TicketTypeName,
    string Status,
    string BuyerName,
    string BuyerEmail,
    string? HolderName,
    string? HolderCpf,
    DateTimeOffset? CheckedInAt);
