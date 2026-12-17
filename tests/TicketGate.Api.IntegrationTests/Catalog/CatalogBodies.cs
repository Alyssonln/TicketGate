namespace TicketGate.Api.IntegrationTests.Catalog;

/// <summary>The JSON contract of an Event in the catalog list, as a client sees it.</summary>
public sealed record EventSummaryBody(
    Guid Id,
    string Name,
    string Category,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset? SalesStartAt,
    string SalesStatus,
    decimal? LowestPrice,
    int AvailableTickets,
    Guid? CoverImageId);

/// <summary>The JSON contract of <c>GET /api/events/{id}</c>.</summary>
public sealed record EventDetailsBody(
    Guid Id,
    string Name,
    string Description,
    string Category,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset? SalesStartAt,
    string SalesStatus,
    int PurchaseLimit,
    IReadOnlyList<TicketTypeBody> TicketTypes,
    Guid? CoverImageId);

public sealed record TicketTypeBody(Guid Id, string Name, decimal Price, int Available);
