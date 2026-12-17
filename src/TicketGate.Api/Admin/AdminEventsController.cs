using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Api.Accounts;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Admin;

namespace TicketGate.Api.Admin;

/// <summary>The Administrator's Events, drafts included.</summary>
[ApiController]
[Route("api/admin/events")]
[Authorize(Policy = Policies.Admin)]
public sealed class AdminEventsController(
    IQueryHandler<ListAllEventsQuery, IReadOnlyList<AdminEventListItem>> listAllEvents) : ControllerBase
{
    /// <summary>Every Event, latest start first.</summary>
    /// <response code="401">Nobody is signed in.</response>
    /// <response code="403">The signed-in account is not an Administrator.</response>
    [HttpGet(Name = "ListAdminEvents")]
    [ProducesResponseType<IReadOnlyList<AdminEventListItem>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    public async Task<IReadOnlyList<AdminEventListItem>> List(CancellationToken cancellationToken) =>
        await listAllEvents.HandleAsync(new ListAllEventsQuery(), cancellationToken);
}
