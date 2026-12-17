namespace TicketGate.Domain;

/// <summary>
/// Something that happened in the domain that other parts react to. Raised by an aggregate and dispatched
/// in-process, inside the transaction that records it (spec #22, "Eventos de domínio").
/// </summary>
#pragma warning disable CA1040 // A marker: what an event carries depends on the event.
public interface IDomainEvent;
#pragma warning restore CA1040
