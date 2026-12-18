using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Cancellations;

namespace TicketGate.Api.Admin;

/// <summary>Why an Administrator refuses a request or cancels a Ticket; required.</summary>
public sealed record CancellationReasonRequest(string? Reason);

/// <summary>The queue of Solicitações de Cancelamento: approve or refuse. Every decision is audited.</summary>
[ApiController]
[Route("api/admin/cancellation-requests")]
[Authorize(Policy = Policies.Admin)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class AdminCancellationsController(
    IQueryHandler<ListPendingCancellationsQuery, IReadOnlyList<PendingCancellation>> listPending,
    ICommandHandler<ApproveCancellationCommand, Result> approve,
    ICommandHandler<RefuseCancellationCommand, Result> refuse) : ControllerBase
{
    /// <summary>Every pending request, oldest first.</summary>
    [HttpGet(Name = "ListPendingCancellations")]
    [ProducesResponseType<IReadOnlyList<PendingCancellation>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<PendingCancellation>> List(CancellationToken cancellationToken) =>
        await listPending.HandleAsync(new ListPendingCancellationsQuery(), cancellationToken);

    /// <summary>
    /// Approves the request: its Ticket is cancelled, its unit goes back on sale and its unit price back to the Buyer
    /// by Pix (Devolução).
    /// </summary>
    /// <response code="404">There is no request with this id.</response>
    /// <response code="409">It was already decided (CancellationAlreadyDecided), or its Event has started (EventStarted).</response>
    [HttpPost("{id:guid}/approve", Name = "ApproveCancellation")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Approve(Guid id, CancellationToken cancellationToken)
    {
        var approved = await approve.HandleAsync(new ApproveCancellationCommand(id), cancellationToken);
        return approved.IsSuccess ? NoContent() : this.ToProblem(approved.Failure!);
    }

    /// <summary>Refuses the request, saying why (the Buyer reads it): its Ticket is Valid again.</summary>
    /// <response code="400">The reason is missing or longer than 500 characters.</response>
    /// <response code="404">There is no request with this id.</response>
    /// <response code="409">It was already decided (CancellationAlreadyDecided).</response>
    [HttpPost("{id:guid}/refuse", Name = "RefuseCancellation")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Refuse(Guid id, CancellationReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var refused = await refuse.HandleAsync(new RefuseCancellationCommand(id, request.Reason), cancellationToken);
        return refused.IsSuccess ? NoContent() : this.ToProblem(refused.Failure!);
    }
}
