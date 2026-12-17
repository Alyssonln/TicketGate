namespace TicketGate.Domain.Events;

/// <summary>
/// What a draft can still lack before it is published. The schedule (end after start, a coherent sales window)
/// and the purchase limit are not here: an Event cannot exist without them.
/// </summary>
public enum PublicationRequirement
{
    TicketType,
    Cover,
}
