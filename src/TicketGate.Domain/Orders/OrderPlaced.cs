namespace TicketGate.Domain.Orders;

/// <summary>
/// An Order is placed for good: its stock is reserved and its Charge issued, so the Buyer can pay it. Raised when the
/// Charge is attached, not when the Order is first saved: one whose Charge the Gateway could not issue is dropped.
/// </summary>
public sealed record OrderPlaced(Order Order) : IDomainEvent;
