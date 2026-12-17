using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Tickets;

namespace TicketGate.Api.Tickets;

/// <summary>A Buyer's Tickets ("Meus ingressos").</summary>
[ApiController]
[Route("api/tickets")]
[Authorize(Policy = Policies.Buyer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class TicketsController(IQueryHandler<ListMyTicketsQuery, IReadOnlyList<TicketView>> listMyTickets) : ControllerBase
{
    /// <summary>
    /// The signed-in Buyer's Tickets, soonest Event first, one per unit bought. <c>qrCode</c> is what the Ticket's QR
    /// encodes, only while it is Valid.
    /// </summary>
    [HttpGet(Name = "ListMyTickets")]
    [ProducesResponseType<IReadOnlyList<TicketView>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TicketView>>> List(CancellationToken cancellationToken) =>
        Ok(await listMyTickets.HandleAsync(new ListMyTicketsQuery(), cancellationToken));
}
