using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;

namespace TicketGate.Api.Accounts;

/// <summary>The signed-in account.</summary>
[ApiController]
[Route("api/me")]
[Authorize]
public sealed class MeController(IQueryHandler<GetCurrentAccountQuery, Account?> getCurrentAccount) : ControllerBase
{
    /// <summary>Who is signed in: id (the Buyer's id), name, e-mail and roles.</summary>
    /// <response code="401">Nobody is signed in.</response>
    [HttpGet(Name = "GetMe")]
    [ProducesResponseType<Account>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    public async Task<ActionResult<Account>> Get(CancellationToken cancellationToken)
    {
        var account = await getCurrentAccount.HandleAsync(new GetCurrentAccountQuery(), cancellationToken);
        // A valid cookie for an account that no longer exists counts as signed out.
        return account is null ? Problem(statusCode: StatusCodes.Status401Unauthorized) : account;
    }
}
