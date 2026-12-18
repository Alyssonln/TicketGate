namespace TicketGate.Api.IntegrationTests.Admin;

/// <summary>
/// The JSON contract of the Administrator's Event form. Times are typed as the venue's clock shows them
/// (no offset); the API converts them with <see cref="TimeZone"/>.
/// </summary>
public sealed record EventFormBody(
    string Name,
    string Description,
    string Category,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTime StartsAt,
    DateTime EndsAt,
    DateTime? SalesStartAt,
    DateTime? SalesEndAt,
    int? PurchaseLimit,
    IReadOnlyList<TicketTypeFormBody> TicketTypes);

/// <summary>A Ticket Type in the form: without an id it is new; with one, it updates that Ticket Type.</summary>
public sealed record TicketTypeFormBody(Guid? Id, string Name, decimal Price, int Capacity);

public sealed record CreatedEventBody(Guid Id);

/// <summary>The JSON contract of <c>GET /api/admin/events/{id}</c>: the form's values plus what the server knows.</summary>
public sealed record AdminEventBody(
    Guid Id,
    string Name,
    string Description,
    string Category,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTime StartsAt,
    DateTime EndsAt,
    DateTime? SalesStartAt,
    DateTime SalesEndAt,
    int PurchaseLimit,
    string Status,
    Guid? CoverImageId,
    IReadOnlyList<string> MissingForPublication,
    IReadOnlyList<AdminTicketTypeBody> TicketTypes);

public sealed record AdminTicketTypeBody(Guid Id, string Name, decimal Price, int Capacity, int Available);

/// <summary>One line of an Event's audit trail.</summary>
public sealed record AuditEntryBody(DateTimeOffset At, string Action, Guid ActorId, string ActorName, string? Detail = null);
