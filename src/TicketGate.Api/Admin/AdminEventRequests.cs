using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TicketGate.Application.Admin;
using TicketGate.Domain.Events;

namespace TicketGate.Api.Admin;

// Requests are records with properties, not positional records: MVC validation reads a positional record's
// attributes from its constructor parameters, while the OpenAPI generator reads them from its properties.

/// <summary>
/// The Administrator's Event form. Dates and times are typed as the venue's clock shows them, without an offset
/// (e.g. <c>2027-03-20T21:00:00</c>); <see cref="TimeZone"/> (an IANA zone of Brazil) turns them into instants.
/// </summary>
public sealed record EventFormRequest
{
    /// <summary>The Event's name.</summary>
    [Required, MaxLength(200)]
    public required string Name { get; init; }

    /// <summary>Plain text; line breaks are kept.</summary>
    [MaxLength(5000)]
    public string? Description { get; init; }

    /// <summary>One of the fixed categories.</summary>
    [JsonRequired]
    public required EventCategory Category { get; init; }

    /// <summary>Where it happens.</summary>
    [Required, MaxLength(200)]
    public required string Venue { get; init; }

    /// <summary>The venue's city.</summary>
    [Required, MaxLength(100)]
    public required string City { get; init; }

    /// <summary>The venue's state (UF), e.g. SP.</summary>
    [Required, StringLength(2, MinimumLength = 2)]
    public required string State { get; init; }

    /// <summary>The venue's IANA time zone, one of Brazil's (e.g. America/Sao_Paulo).</summary>
    [Required, MaxLength(64)]
    public required string TimeZone { get; init; }

    /// <summary>When it starts, at the venue.</summary>
    [JsonRequired]
    public required DateTime StartsAt { get; init; }

    /// <summary>When it ends, at the venue; after the start.</summary>
    [JsonRequired]
    public required DateTime EndsAt { get; init; }

    /// <summary>When sales open, at the venue; empty to open them as soon as it is published.</summary>
    public DateTime? SalesStartAt { get; init; }

    /// <summary>When sales close, at the venue; empty to close them at the start, at the latest at the end.</summary>
    public DateTime? SalesEndAt { get; init; }

    /// <summary>How many Tickets one Buyer may hold; 6 when empty.</summary>
    [Range(1, 100)]
    public int? PurchaseLimit { get; init; }

    /// <summary>The Ticket Types the Event will have: new ones without an id, existing ones with theirs.</summary>
    [Required, MaxLength(20)]
    public required IReadOnlyList<TicketTypeFormRequest> TicketTypes { get; init; }

    public EventForm ToForm() => new(
        Name,
        Description ?? "",
        Category,
        Venue,
        City,
        State,
        TimeZone,
        StartsAt,
        EndsAt,
        SalesStartAt,
        SalesEndAt,
        PurchaseLimit ?? Event.DefaultPurchaseLimit,
        [.. TicketTypes.Select(t => new TicketTypeForm(t.Id, t.Name, t.Price, t.Capacity))]);
}

/// <summary>A Ticket Type in the form.</summary>
public sealed record TicketTypeFormRequest
{
    /// <summary>Empty for a new Ticket Type; the id of an existing one to update it.</summary>
    public Guid? Id { get; init; }

    /// <summary>E.g. Pista, VIP, Meia.</summary>
    [Required, MaxLength(100)]
    public required string Name { get; init; }

    /// <summary>In reais, with at most two decimal places.</summary>
    [Range(typeof(decimal), "0", "99999999")]
    public required decimal Price { get; init; }

    /// <summary>How many Tickets of this type exist.</summary>
    [Range(1, 1_000_000)]
    public required int Capacity { get; init; }
}

/// <summary>The id of the Event just created.</summary>
public sealed record CreatedEventResponse(Guid Id);
