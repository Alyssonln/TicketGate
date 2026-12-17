using System.ComponentModel.DataAnnotations;

namespace TicketGate.Api.Orders;

// Requests are records with properties, not positional records: MVC validation reads a positional record's
// attributes from its constructor parameters, while the OpenAPI generator reads them from its properties.

/// <summary>Units of Ticket Types of one Event. The UI sends a single Ticket Type; several are accepted.</summary>
public sealed record PlaceOrderRequest
{
    [Required]
    public required Guid EventId { get; init; }

    [Required, MinLength(1), MaxLength(10)]
    public required IReadOnlyList<PlaceOrderItemRequest> Items { get; init; }
}

public sealed record PlaceOrderItemRequest
{
    [Required]
    public required Guid TicketTypeId { get; init; }

    /// <summary>How many Tickets of this type.</summary>
    [Range(1, 100)]
    public required int Quantity { get; init; }
}
