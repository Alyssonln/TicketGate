namespace TicketGate.Domain.Orders;

/// <summary>An Order's Reservation ended without payment: it is Expired and its stock is back on sale.</summary>
public sealed record OrderExpired(Order Order) : IDomainEvent;
