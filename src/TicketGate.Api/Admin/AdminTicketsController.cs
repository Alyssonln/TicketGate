using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Admin;

namespace TicketGate.Api.Admin;

/// <summary>Every Buyer's Tickets, for the Administrator helping someone at the door.</summary>
[ApiController]
[Route("api/admin/tickets")]
[Authorize(Policy = Policies.Admin)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class AdminTicketsController(
    IQueryHandler<SearchAdminTicketsQuery, IReadOnlyList<AdminTicketView>> searchTickets) : ControllerBase
{
    /// <summary>
    /// The Tickets of the Order with this code, or, when <paramref name="search"/> has an @, of the Buyer with this
    /// e-mail; both ignore case. The Holder's CPF comes masked.
    /// </summary>
    /// <response code="400">The search is blank.</response>
    [HttpGet(Name = "SearchAdminTickets")]
    [ProducesResponseType<IReadOnlyList<AdminTicketView>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<IReadOnlyList<AdminTicketView>>> Search(
        string? search, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            ModelState.AddModelError("Search", "Informe o Código do Pedido ou o e-mail do Comprador.");
            return ValidationProblem(ModelState);
        }

        return Ok(await searchTickets.HandleAsync(new SearchAdminTicketsQuery(search), cancellationToken));
    }
}
