namespace TicketGate.Domain;

/// <summary>
/// An invariant of the domain was violated. Callers validate input before reaching the domain,
/// so this signals a programming error or a request that slipped past validation, not an expected outcome.
/// </summary>
public sealed class DomainException(string message) : Exception(message);
