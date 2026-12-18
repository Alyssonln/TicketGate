using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Cancellations;
using TicketGate.Application.Tickets;

namespace TicketGate.Api.Tickets;

/// <summary>A Buyer's Tickets ("Meus ingressos").</summary>
[ApiController]
[Route("api/tickets")]
[Authorize(Policy = Policies.Buyer)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class TicketsController(
    IQueryHandler<ListMyTicketsQuery, IReadOnlyList<TicketView>> listMyTickets,
    ICommandHandler<SetTicketHolderCommand, Result<TicketView>> setHolder,
    ICommandHandler<RegenerateTicketQrCommand, Result<TicketView>> regenerateQr,
    ICommandHandler<RequestTicketCancellationCommand, Result<TicketView>> requestCancellation) : ControllerBase
{
    /// <summary>
    /// Asks to cancel the Ticket (Solicitação de Cancelamento), with an optional reason, until its Event starts. It waits
    /// for an Administrator as CancellationRequested, without its QR; approved, its unit price comes back by Pix.
    /// </summary>
    /// <response code="400">The reason is longer than 500 characters.</response>
    /// <response code="404">No Ticket of this Buyer has this id.</response>
    /// <response code="409">The Event has started (EventStarted), or the Ticket is not Valid (TicketNotValid).</response>
    [HttpPost("{id:guid}/cancellation", Name = "RequestTicketCancellation")]
    [ProducesResponseType<TicketView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<TicketView>> RequestCancellation(
        Guid id, RequestTicketCancellationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await requestCancellation.HandleAsync(
            new RequestTicketCancellationCommand(id, request.Reason), cancellationToken);
        return result.IsSuccess ? result.Value : this.ToProblem(result.Failure!);
    }

    /// <summary>
    /// The signed-in Buyer's Tickets, soonest Event first, one per unit bought. <c>qrCode</c> is what the Ticket's QR
    /// encodes, only while it is Valid; <c>holderCpf</c> is always masked.
    /// </summary>
    [HttpGet(Name = "ListMyTickets")]
    [ProducesResponseType<IReadOnlyList<TicketView>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TicketView>>> List(CancellationToken cancellationToken) =>
        Ok(await listMyTickets.HandleAsync(new ListMyTicketsQuery(), cancellationToken));

    /// <summary>Sets or changes who will use the Ticket (its Holder), until the Event starts.</summary>
    /// <response code="400">The CPF's check digits are wrong, or the name is too long.</response>
    /// <response code="404">No Ticket of this Buyer has this id.</response>
    /// <response code="409">The Event has started (EventStarted), or the Ticket is no longer Valid (TicketNotValid).</response>
    [HttpPut("{id:guid}/holder", Name = "SetTicketHolder")]
    [ProducesResponseType<TicketView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<TicketView>> SetHolder(Guid id, SetTicketHolderRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await setHolder.HandleAsync(new SetTicketHolderCommand(id, request.Name, request.Cpf), cancellationToken);
        return result.IsSuccess ? result.Value : this.ToProblem(result.Failure!);
    }

    /// <summary>Gives the Ticket a new QR; the previous one stops working at once.</summary>
    /// <response code="404">No Ticket of this Buyer has this id.</response>
    /// <response code="409">The Ticket is no longer Valid (TicketNotValid).</response>
    [HttpPost("{id:guid}/qr", Name = "RegenerateTicketQr")]
    [ProducesResponseType<TicketView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<ActionResult<TicketView>> RegenerateQr(Guid id, CancellationToken cancellationToken)
    {
        var result = await regenerateQr.HandleAsync(new RegenerateTicketQrCommand(id), cancellationToken);
        return result.IsSuccess ? result.Value : this.ToProblem(result.Failure!);
    }
}
