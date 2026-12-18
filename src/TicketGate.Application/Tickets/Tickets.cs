using TicketGate.Application.Abstractions;
using TicketGate.Application.Cancellations;
using TicketGate.Application.Refunds;
using TicketGate.Domain.Refunds;
using TicketGate.Domain.Orders;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Tickets;

/// <summary>
/// Port: the token a Ticket's QR carries, derived from a key kept out of the database (HMAC), so the platform can
/// show it again while the database keeps only its hash. A new <paramref name="qrVersion"/> gives a new token.
/// </summary>
public interface ITicketTokens
{
    string TokenFor(Guid ticketId, int qrVersion);
}

/// <summary>A Ticket with what "Meus ingressos" shows about its Order and Event.</summary>
public sealed record TicketListing(
    Guid Id,
    int QrVersion,
    TicketStatus Status,
    string OrderCode,
    Guid EventId,
    string EventName,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset EventStartsAt,
    string TicketTypeName,
    string? HolderName,
    Cpf? HolderCpf,
    DateTimeOffset? CheckedInAt);

/// <summary>Port: Tickets.</summary>
public interface ITicketRepository
{
    /// <summary>Tracks the new Ticket; saved by the unit of work.</summary>
    void Add(Ticket ticket);

    /// <summary>One of the Buyer's Tickets, tracked so the unit of work saves its changes; null if not theirs.</summary>
    Task<Ticket?> FindForBuyerAsync(Guid ticketId, Guid buyerId, CancellationToken cancellationToken);

    /// <summary>The Ticket whose current QR carries <paramref name="token"/>; a replaced QR finds nothing.</summary>
    Task<Ticket?> FindByTokenAsync(string token, CancellationToken cancellationToken);

    /// <summary>The Buyer's Tickets, soonest Event first.</summary>
    Task<IReadOnlyList<TicketListing>> ListForBuyerAsync(Guid buyerId, CancellationToken cancellationToken);

    /// <summary>One of the Buyer's Tickets as "Meus ingressos" lists it; null if not theirs.</summary>
    Task<TicketListing?> FindListingForBuyerAsync(Guid ticketId, Guid buyerId, CancellationToken cancellationToken);

    /// <summary>Any Buyer's Ticket (for an Administrator), not tracked.</summary>
    Task<Ticket?> FindAsync(Guid ticketId, CancellationToken cancellationToken);

    /// <summary>
    /// <paramref name="current"/> → <paramref name="target"/> if the Ticket is still <paramref name="current"/> (a conditional
    /// UPDATE); false when something else changed it first. Not for cancelling: see <see cref="CancelAsync"/>.
    /// </summary>
    Task<bool> ChangeStatusAsync(Guid ticketId, TicketStatus current, TicketStatus target, CancellationToken cancellationToken);

    /// <summary>
    /// <paramref name="from"/> → Cancelled, and its unit back on sale, if the Ticket is still <paramref name="from"/>;
    /// false when something else changed it first. Inside the caller's transaction.
    /// </summary>
    Task<bool> CancelAsync(Guid ticketId, TicketStatus from, CancellationToken cancellationToken);

    /// <summary>
    /// Valid → CheckedIn at <paramref name="now"/> by <paramref name="administratorId"/>, if the Ticket is still Valid,
    /// of <paramref name="eventId"/>, and its current QR is <paramref name="tokenHash"/>'s (a conditional UPDATE: of two
    /// scans at once, one wins); false otherwise.
    /// </summary>
    Task<bool> CheckInAsync(
        Guid ticketId, Guid eventId, byte[] tokenHash, DateTimeOffset now, Guid administratorId, CancellationToken cancellationToken);
}

/// <summary>A paid Order gets one Ticket per unit, each with its own QR, in the transaction that paid it.</summary>
public sealed class IssueTicketsWhenOrderPaid(ITicketRepository tickets, ITicketTokens tokens, TimeProvider clock)
    : IDomainEventHandler<OrderPaid>
{
    public Task HandleAsync(OrderPaid domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var now = clock.GetUtcNow();
        var order = domainEvent.Order;
        foreach (var item in order.Items)
        {
            for (var unit = 0; unit < item.Quantity; unit++)
            {
                var id = Guid.CreateVersion7(now);
                tickets.Add(Ticket.Issue(id, order, item, tokens.TokenFor(id, 1), now));
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// A Ticket as its Buyer sees it in "Meus ingressos". <see cref="QrCode"/> is what the QR encodes, only while the
/// Ticket is Valid: a used or cancelled Ticket shows its status instead. <see cref="HolderCpf"/> is always masked.
/// <see cref="Cancellation"/> is its latest Solicitação de Cancelamento (pending, approved, or refused and why), and
/// <see cref="Refund"/> the Devolução of its price once it is cancelled.
/// </summary>
public sealed record TicketView(
    Guid Id,
    string OrderCode,
    Guid EventId,
    string EventName,
    string Venue,
    string City,
    string State,
    string TimeZone,
    DateTimeOffset EventStartsAt,
    string TicketTypeName,
    TicketStatus Status,
    string? QrCode,
    string? HolderName,
    string? HolderCpf,
    DateTimeOffset? CheckedInAt,
    TicketCancellationView? Cancellation,
    TicketRefundView? Refund)
{
    internal static TicketView From(
        TicketListing listing, ITicketTokens tokens, CancellationRequest? cancellation, Refund? refund) =>
        new(
            listing.Id,
            listing.OrderCode,
            listing.EventId,
            listing.EventName,
            listing.Venue,
            listing.City,
            listing.State,
            listing.TimeZone,
            listing.EventStartsAt,
            listing.TicketTypeName,
            listing.Status,
            listing.Status == TicketStatus.Valid ? tokens.TokenFor(listing.Id, listing.QrVersion) : null,
            listing.HolderName,
            listing.HolderCpf?.Masked,
            listing.CheckedInAt,
            cancellation is null
                ? null
                : new TicketCancellationView(
                    cancellation.Status,
                    cancellation.Reason,
                    cancellation.RefusalReason,
                    cancellation.RequestedAt,
                    cancellation.DecidedAt),
            refund is null ? null : new TicketRefundView(refund.Amount.Amount, refund.Status, refund.RequestedAt, refund.CompletedAt));
}

/// <summary>A Ticket's latest Solicitação de Cancelamento as its Buyer follows it.</summary>
public sealed record TicketCancellationView(
    CancellationRequestStatus Status,
    string? Reason,
    string? RefusalReason,
    DateTimeOffset RequestedAt,
    DateTimeOffset? DecidedAt);

/// <summary>The Devolução of a cancelled Ticket's price: Requested until the provider gives it back (Completed).</summary>
public sealed record TicketRefundView(decimal Amount, RefundStatus Status, DateTimeOffset RequestedAt, DateTimeOffset? CompletedAt);

public sealed record ListMyTicketsQuery;

/// <summary>The signed-in Buyer's Tickets; nobody sees another Buyer's.</summary>
public sealed class ListMyTicketsHandler(TicketViews views, ICurrentUser currentUser)
    : IQueryHandler<ListMyTicketsQuery, IReadOnlyList<TicketView>>
{
    public Task<IReadOnlyList<TicketView>> HandleAsync(ListMyTicketsQuery query, CancellationToken cancellationToken)
    {
        var buyerId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Buyer has Tickets.");
        return views.ListForBuyerAsync(buyerId, cancellationToken);
    }
}

/// <summary>A Buyer's Tickets as "Meus ingressos" shows them, with their cancellations and Devoluções.</summary>
public sealed class TicketViews(
    ITicketRepository tickets, ITicketTokens tokens, ICancellationRepository cancellations, IRefundRepository refunds)
{
    public async Task<IReadOnlyList<TicketView>> ListForBuyerAsync(Guid buyerId, CancellationToken cancellationToken) =>
        await ViewsAsync(await tickets.ListForBuyerAsync(buyerId, cancellationToken), cancellationToken);

    public async Task<TicketView> ForBuyerAsync(Guid ticketId, Guid buyerId, CancellationToken cancellationToken)
    {
        var listing = await tickets.FindListingForBuyerAsync(ticketId, buyerId, cancellationToken)
            ?? throw new InvalidOperationException($"Ticket {ticketId} is gone.");
        return (await ViewsAsync([listing], cancellationToken))[0];
    }

    private async Task<IReadOnlyList<TicketView>> ViewsAsync(
        IReadOnlyList<TicketListing> listings, CancellationToken cancellationToken)
    {
        var ids = listings.Select(l => l.Id).ToList();
        var latest = (await cancellations.ListLatestForTicketsAsync(ids, cancellationToken)).ToDictionary(c => c.TicketId);
        var given = (await refunds.ListForTicketsAsync(ids, cancellationToken)).ToDictionary(r => r.TicketId!.Value);
        return
        [
            .. listings.Select(l => TicketView.From(l, tokens, latest.GetValueOrDefault(l.Id), given.GetValueOrDefault(l.Id))),
        ];
    }
}
