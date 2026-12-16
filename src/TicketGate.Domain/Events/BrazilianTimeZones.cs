namespace TicketGate.Domain.Events;

/// <summary>The IANA time zones an Event's venue may be in: Brazil's, and only Brazil's.</summary>
public static class BrazilianTimeZones
{
    public static IReadOnlySet<string> Ids { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "America/Noronha",
        "America/Belem",
        "America/Fortaleza",
        "America/Recife",
        "America/Araguaina",
        "America/Maceio",
        "America/Bahia",
        "America/Sao_Paulo",
        "America/Campo_Grande",
        "America/Cuiaba",
        "America/Santarem",
        "America/Porto_Velho",
        "America/Boa_Vista",
        "America/Manaus",
        "America/Eirunepe",
        "America/Rio_Branco",
    };

    public static TimeZoneInfo Find(string id) =>
        Ids.Contains(id)
            ? TimeZoneInfo.FindSystemTimeZoneById(id)
            : throw new DomainException($"'{id}' is not a Brazilian time zone.");
}
