using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Admin;
using TicketGate.Application.Cancellations;

namespace TicketGate.Api.Admin;

/// <summary>Every Buyer's Tickets, for the Administrator helping someone at the door.</summary>
[ApiController]
[Route("api/admin/tickets")]
[Authorize(Policy = Policies.Admin)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class AdminTicketsController(
    IQueryHandler<SearchAdminTicketsQuery, IReadOnlyList<AdminTicketView>> searchTickets,
    ICommandHandler<CancelTicketCommand, Result> cancelTicket) : ControllerBase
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

    /// <summary>
    /// Cancels a Valid Ticket directly (e.g. fraud), saying why: its unit goes back on sale and its unit price back to
    /// the Buyer by Pix (Devolução). A Ticket with a pending request is decided in the queue instead.
    /// </summary>
    /// <response code="400">The reason is missing or longer than 500 characters.</response>
    /// <response code="404">There is no Ticket with this id.</response>
    /// <response code="409">The Ticket is not Valid (TicketNotValid): used, cancelled, or with a pending request.</response>
    [HttpPost("{id:guid}/cancel", Name = "CancelAdminTicket")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Cancel(Guid id, CancellationReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var cancelled = await cancelTicket.HandleAsync(new CancelTicketCommand(id, request.Reason), cancellationToken);
        return cancelled.IsSuccess ? NoContent() : this.ToProblem(cancelled.Failure!);
    }
}
