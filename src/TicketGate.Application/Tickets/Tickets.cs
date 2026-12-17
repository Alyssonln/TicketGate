using TicketGate.Application.Abstractions;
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
    DateTimeOffset? CheckedInAt)
{
    internal static TicketView From(TicketListing listing, ITicketTokens tokens) =>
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
            listing.CheckedInAt);
}

public sealed record ListMyTicketsQuery;

/// <summary>The signed-in Buyer's Tickets; nobody sees another Buyer's.</summary>
public sealed class ListMyTicketsHandler(ITicketRepository tickets, ITicketTokens tokens, ICurrentUser currentUser)
    : IQueryHandler<ListMyTicketsQuery, IReadOnlyList<TicketView>>
{
    public async Task<IReadOnlyList<TicketView>> HandleAsync(ListMyTicketsQuery query, CancellationToken cancellationToken)
    {
        var buyerId = currentUser.Id ?? throw new InvalidOperationException("Only a signed-in Buyer has Tickets.");
        var listings = await tickets.ListForBuyerAsync(buyerId, cancellationToken);
        return [.. listings.Select(listing => TicketView.From(listing, tokens))];
    }
}
