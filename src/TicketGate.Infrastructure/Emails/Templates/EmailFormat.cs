using System.Globalization;
using TicketGate.Application.Emails;
using TicketGate.Domain.Events;

namespace TicketGate.Infrastructure.Emails.Templates;

/// <summary>How the e-mails write money and time: pt-BR, an Event's time in its own zone, deadlines in Brasília's.</summary>
public static class EmailFormat
{
    private const string Brasilia = "America/Sao_Paulo";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Brl(decimal amount) => amount.ToString("C", PtBr);

    /// <summary>e.g. "sábado, 20 de março de 2027, 21:00", where the Event happens.</summary>
    public static string EventStart(EmailEvent @event)
    {
        ArgumentNullException.ThrowIfNull(@event);

        var local = TimeZoneInfo.ConvertTime(@event.StartsAt, BrazilianTimeZones.Find(@event.TimeZoneId));
        return local.ToString("dddd, d 'de' MMMM 'de' yyyy, HH:mm", PtBr);
    }

    /// <summary>e.g. "10/01/2027 às 12:15 (horário de Brasília)".</summary>
    public static string BrasiliaTime(DateTimeOffset at)
    {
        var local = TimeZoneInfo.ConvertTime(at, BrazilianTimeZones.Find(Brasilia));
        return local.ToString("dd/MM/yyyy 'às' HH:mm", PtBr) + " (horário de Brasília)";
    }

    public static string Place(EmailEvent @event)
    {
        ArgumentNullException.ThrowIfNull(@event);

        return $"{@event.Venue} · {@event.City}/{@event.State}";
    }

    public static string Tickets(int count) => count == 1 ? "1 ingresso" : $"{count} ingressos";
}
