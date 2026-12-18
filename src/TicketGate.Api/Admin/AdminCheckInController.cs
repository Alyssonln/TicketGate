using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Tickets;

namespace TicketGate.Api.Admin;

/// <summary>A scan at the door: the Event being checked in, and what the Ticket's QR carries (scanned or typed).</summary>
public sealed record CheckInRequest(Guid EventId, string? Code);

/// <summary>Check-in at the door, by an Administrator.</summary>
[ApiController]
[Route("api/admin/checkin")]
[Authorize(Policy = Policies.Admin)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
public sealed class AdminCheckInController(ICommandHandler<CheckInTicketCommand, Result<CheckInResult>> checkIn)
    : ControllerBase
{
    /// <summary>
    /// Lets the Ticket in, once, if it is a Valid Ticket of the Event and the door is open (from 3 hours before the start until the end). A refusal is an answer too (200, not accepted), with its reason.
    /// </summary>
    /// <response code="400">The code is blank.</response>
    /// <response code="404">There is no Event with this id.</response>
    [HttpPost(Name = "CheckInTicket")]
    [ProducesResponseType<CheckInResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<CheckInResult>> CheckIn(CheckInRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = await checkIn.HandleAsync(new CheckInTicketCommand(request.EventId, request.Code), cancellationToken);
        return result.IsSuccess ? result.Value : this.ToProblem(result.Failure!);
    }
}
