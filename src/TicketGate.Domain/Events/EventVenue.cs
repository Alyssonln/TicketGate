namespace TicketGate.Domain.Events;

/// <summary>Where an Event happens: one venue in one city of a Brazilian state (UF, e.g. "SP").</summary>
public sealed record EventVenue(string Name, string City, string State)
{
    private static readonly HashSet<string> States = new(StringComparer.Ordinal)
    {
        "AC", "AL", "AP", "AM", "BA", "CE", "DF", "ES", "GO", "MA", "MT", "MS", "MG", "PA",
        "PB", "PR", "PE", "PI", "RJ", "RN", "RS", "RO", "RR", "SC", "SP", "SE", "TO",
    };

    /// <summary>Whether this is the code of a Brazilian state (UF), in capitals.</summary>
    public static bool IsState(string state) => States.Contains(state);

    internal void EnsureValid()
    {
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(City))
        {
            throw new DomainException("A venue needs a name and a city.");
        }

        if (!States.Contains(State))
        {
            throw new DomainException($"'{State}' is not a Brazilian state (UF).");
        }
    }
}
