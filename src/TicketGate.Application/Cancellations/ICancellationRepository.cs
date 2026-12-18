using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Cancellations;

/// <summary>A pending Solicitação de Cancelamento as the Administrator's queue shows it.</summary>
public sealed record PendingCancellation(
    Guid Id,
    Guid TicketId,
    Guid OrderId,
    string OrderCode,
    Guid EventId,
    string EventName,
    DateTimeOffset EventStartsAt,
    string TimeZone,
    string TicketTypeName,
    decimal UnitPrice,
    string BuyerName,
    string BuyerEmail,
    string? HolderName,
    string? Reason,
    DateTimeOffset RequestedAt);

/// <summary>
/// Port: Solicitações de Cancelamento. Deciding one is a conditional UPDATE (Pending → Approved | Refused): of two
/// callers deciding the same request at once, only one changes it.
/// </summary>
public interface ICancellationRepository
{
    /// <summary>Tracks the new request; saved by the unit of work, with its Ticket's change.</summary>
    void Add(CancellationRequest request);

    Task<CancellationRequest?> FindAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>Every pending request, oldest first, with what the queue shows of its Ticket, Order, Event and Buyer.</summary>
    Task<IReadOnlyList<PendingCancellation>> ListPendingAsync(CancellationToken cancellationToken);

    /// <summary>Pending requests whose Event has started by <paramref name="now"/>, oldest first.</summary>
    Task<IReadOnlyList<CancellationRequest>> ListPendingOfStartedEventsAsync(
        DateTimeOffset now, int limit, CancellationToken cancellationToken);

    /// <summary>Each Ticket's latest request, if it has any.</summary>
    Task<IReadOnlyList<CancellationRequest>> ListLatestForTicketsAsync(
        IReadOnlyCollection<Guid> ticketIds, CancellationToken cancellationToken);

    /// <summary>
    /// Records <paramref name="decided"/>'s decision if it is still pending in the database; false when another
    /// decision got there first.
    /// </summary>
    Task<bool> DecideAsync(CancellationRequest decided, CancellationToken cancellationToken);
}
