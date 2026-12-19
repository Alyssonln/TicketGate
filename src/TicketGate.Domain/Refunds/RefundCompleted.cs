namespace TicketGate.Domain.Refunds;

/// <summary>The Pix provider gave a Devolução back to the Buyer.</summary>
public sealed record RefundCompleted(Refund Refund) : IDomainEvent;
