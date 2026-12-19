namespace TicketGate.Domain.Tickets;

/// <summary>A Solicitação de Cancelamento was approved or refused (by an Administrator, or by its Event starting).</summary>
public sealed record CancellationRequestDecided(CancellationRequest Request) : IDomainEvent;
