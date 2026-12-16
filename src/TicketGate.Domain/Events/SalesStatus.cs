namespace TicketGate.Domain.Events;

/// <summary>Whether a Buyer can create an Order for an Event right now; derived from the clock and the stock.</summary>
public enum SalesStatus
{
    NotYetOpen,
    Open,
    SoldOut,
    Closed,
}
