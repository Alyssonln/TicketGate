using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TicketGate.Application.Admin;
using TicketGate.Domain.Events;

namespace TicketGate.Api.Admin;

/// <summary>
/// The Administrator's Event form. Dates and times are typed as the venue's clock shows them, without an offset
/// (e.g. <c>2027-03-20T21:00:00</c>); <see cref="TimeZone"/> (an IANA zone of Brazil) turns them into instants.
/// </summary>
/// <param name="Name">The Event's name.</param>
/// <param name="Description">Plain text; line breaks are kept.</param>
/// <param name="Category">One of the fixed categories.</param>
/// <param name="Venue">Where it happens.</param>
/// <param name="City">The venue's city.</param>
/// <param name="State">The venue's state (UF), e.g. SP.</param>
/// <param name="TimeZone">The venue's IANA time zone, one of Brazil's (e.g. America/Sao_Paulo).</param>
/// <param name="StartsAt">When it starts, at the venue.</param>
/// <param name="EndsAt">When it ends, at the venue; after the start.</param>
/// <param name="SalesStartAt">When sales open, at the venue; empty to open them as soon as it is published.</param>
/// <param name="SalesEndAt">When sales close, at the venue; empty to close them at the start, at the latest at the end.</param>
/// <param name="PurchaseLimit">How many Tickets one Buyer may hold; 6 when empty.</param>
/// <param name="TicketTypes">The Ticket Types the Event will have: new ones without an id, existing ones with theirs.</param>
public sealed record EventFormRequest(
    [property: Required, MaxLength(200)] string Name,
    [property: MaxLength(5000)] string? Description,
    [property: JsonRequired] EventCategory Category,
    [property: Required, MaxLength(200)] string Venue,
    [property: Required, MaxLength(100)] string City,
    [property: Required, StringLength(2, MinimumLength = 2)] string State,
    [property: Required, MaxLength(64)] string TimeZone,
    [property: JsonRequired] DateTime StartsAt,
    [property: JsonRequired] DateTime EndsAt,
    DateTime? SalesStartAt,
    DateTime? SalesEndAt,
    [property: Range(1, 100)] int? PurchaseLimit,
    [property: Required, MaxLength(20)] IReadOnlyList<TicketTypeFormRequest> TicketTypes)
{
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
/// <param name="Id">Empty for a new Ticket Type; the id of an existing one to update it.</param>
/// <param name="Name">E.g. Pista, VIP, Meia.</param>
/// <param name="Price">In reais, with at most two decimal places.</param>
/// <param name="Capacity">How many Tickets of this type exist.</param>
public sealed record TicketTypeFormRequest(
    Guid? Id,
    [property: Required, MaxLength(100)] string Name,
    [property: Range(typeof(decimal), "0", "99999999")] decimal Price,
    [property: Range(1, 1_000_000)] int Capacity);

/// <summary>The id of the Event just created.</summary>
public sealed record CreatedEventResponse(Guid Id);
