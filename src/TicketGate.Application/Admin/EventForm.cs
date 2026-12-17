using TicketGate.Application.Abstractions;
using TicketGate.Domain;
using TicketGate.Domain.Events;

namespace TicketGate.Application.Admin;

/// <summary>
/// What the Administrator types to create or edit an Event. Times are wall-clock times at the venue, in
/// <see cref="TimeZone"/> (no offset); they become UTC instants here, so nobody does time zone sums by hand.
/// </summary>
public sealed record EventForm(
    string Name,
    string Description,
    EventCategory Category,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTime StartsAt,
    DateTime EndsAt,
    DateTime? SalesStartAt,
    DateTime? SalesEndAt,
    int PurchaseLimit,
    IReadOnlyList<TicketTypeForm> TicketTypes);

/// <summary>A Ticket Type in the form: without an id it is new; with one, it updates that Ticket Type.</summary>
public sealed record TicketTypeForm(Guid? Id, string Name, decimal Price, int Capacity);

/// <summary>
/// The form checked and turned into domain values. Every rule the domain enforces is checked here first,
/// so the Administrator gets a message on the field at fault instead of a server error.
/// Field names are the API's (PascalCase, like the rest of its validation errors).
/// </summary>
internal sealed record ValidEventForm(EventVenue Venue, EventSchedule Schedule)
{
    public static Result<ValidEventForm> From(EventForm form)
    {
        if (!BrazilianTimeZones.Ids.Contains(form.TimeZone))
        {
            return Invalid("TimeZone", "Escolha um fuso horário brasileiro.");
        }

        var state = form.State.Trim().ToUpperInvariant();
        if (!EventVenue.IsState(state))
        {
            return Invalid("State", "Informe a sigla de um estado brasileiro (UF), como SP.");
        }

        var timeZone = BrazilianTimeZones.Find(form.TimeZone);
        var startsAt = ToUtc(form.StartsAt, timeZone, "StartsAt");
        var endsAt = ToUtc(form.EndsAt, timeZone, "EndsAt");
        var salesStart = form.SalesStartAt is { } localSalesStart ? ToUtc(localSalesStart, timeZone, "SalesStartAt") : null;
        var salesEnd = form.SalesEndAt is { } localSalesEnd ? ToUtc(localSalesEnd, timeZone, "SalesEndAt") : null;
        if (new[] { startsAt, endsAt, salesStart, salesEnd }.FirstOrDefault(r => r is { IsSuccess: false }) is { } invalid)
        {
            return invalid.Failure!;
        }

        if (endsAt.Value <= startsAt.Value)
        {
            return Invalid("EndsAt", "O término precisa ser depois do início.");
        }

        DateTimeOffset? salesStartAt = salesStart?.Value;
        var salesEndAt = salesEnd?.Value ?? startsAt.Value;
        if (salesEndAt > endsAt.Value)
        {
            return Invalid("SalesEndAt", "As vendas podem ir no máximo até o término do evento.");
        }

        if (salesStartAt >= salesEndAt)
        {
            return Invalid("SalesStartAt", "O início das vendas precisa ser antes do fim das vendas.");
        }

        for (var i = 0; i < form.TicketTypes.Count; i++)
        {
            var ticketType = form.TicketTypes[i];
            if (string.IsNullOrWhiteSpace(ticketType.Name))
            {
                return Invalid($"TicketTypes[{i}].Name", "Dê um nome ao tipo de ingresso.");
            }

            if (ticketType.Price < 0 || decimal.Round(ticketType.Price, 2) != ticketType.Price)
            {
                return Invalid($"TicketTypes[{i}].Price", "Informe um preço em reais, com até dois centavos.");
            }

            if (ticketType.Capacity < 1)
            {
                return Invalid($"TicketTypes[{i}].Capacity", "A capacidade precisa ser de pelo menos 1 ingresso.");
            }
        }

        return new ValidEventForm(
            new EventVenue(form.Venue.Trim(), form.City.Trim(), state),
            EventSchedule.Create(form.TimeZone, startsAt.Value, endsAt.Value, salesStartAt, salesEnd?.Value));
    }

    private static Result<DateTimeOffset> ToUtc(DateTime local, TimeZoneInfo timeZone, string field)
    {
        if (local.Kind != DateTimeKind.Unspecified)
        {
            return Invalid<DateTimeOffset>(field, "Informe a data e a hora no horário do local, sem fuso.");
        }

        if (timeZone.IsInvalidTime(local))
        {
            return Invalid<DateTimeOffset>(field, "Esse horário não existe nesse fuso.");
        }

        return new DateTimeOffset(local, timeZone.GetUtcOffset(local)).ToUniversalTime();
    }

    private static Failure Invalid(string field, string message) =>
        new(FailureKind.Validation, "InvalidEvent", message, field);

    private static Result<T> Invalid<T>(string field, string message) => Invalid(field, message);
}
