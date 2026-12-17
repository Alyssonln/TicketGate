namespace TicketGate.Domain.Orders;

/// <summary>An Order's Pix was confirmed in time: its Tickets are to be issued, one per unit.</summary>
public sealed record OrderPaid(Order Order) : IDomainEvent;
