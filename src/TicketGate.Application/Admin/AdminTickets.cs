using TicketGate.Application.Abstractions;
using TicketGate.Domain.Tickets;

namespace TicketGate.Application.Admin;

/// <summary>A Ticket as the Administrator's search shows it; the Holder's CPF only masked.</summary>
public sealed record AdminTicketView(
    Guid Id,
    Guid OrderId,
    string OrderCode,
    string EventName,
    string TicketTypeName,
    TicketStatus Status,
    string BuyerName,
    string BuyerEmail,
    string? HolderName,
    string? HolderCpf,
    DateTimeOffset? CheckedInAt);

/// <param name="Search">An Order's code, or (with an @) a Buyer's e-mail; either ignoring case. Blank finds nothing.</param>
public sealed record SearchAdminTicketsQuery(string? Search);

/// <summary>Tickets of one Order, or of one Buyer, for helping someone at the door.</summary>
public sealed class SearchAdminTicketsHandler(IAdminSalesReader reader)
    : IQueryHandler<SearchAdminTicketsQuery, IReadOnlyList<AdminTicketView>>
{
    public async Task<IReadOnlyList<AdminTicketView>> HandleAsync(
        SearchAdminTicketsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (string.IsNullOrWhiteSpace(query.Search))
        {
            return [];
        }

        var search = query.Search.Trim();
        var rows = search.Contains('@', StringComparison.Ordinal)
            ? await reader.SearchTicketsAsync(null, search, cancellationToken)
            : await reader.SearchTicketsAsync(search, null, cancellationToken);

        return
        [
            .. rows.Select(r => new AdminTicketView(
                r.Ticket.Id,
                r.Ticket.OrderId,
                r.OrderCode,
                r.EventName,
                r.Ticket.TicketTypeName,
                r.Ticket.Status,
                r.Buyer.Name,
                r.Buyer.Email,
                r.Ticket.HolderName,
                r.Ticket.HolderCpf?.Masked,
                r.Ticket.CheckedInAt)),
        ];
    }
}
