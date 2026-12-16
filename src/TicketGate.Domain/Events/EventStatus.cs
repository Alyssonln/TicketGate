namespace TicketGate.Domain.Events;

/// <summary>Only a published Event is shown to Buyers. "Ended" is not a status: it is derived from the end.</summary>
public enum EventStatus
{
    Draft,
    Published,
}
