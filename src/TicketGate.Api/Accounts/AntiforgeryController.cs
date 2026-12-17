using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TicketGate.Api.Accounts;

/// <summary>Hands the SPA its antiforgery token; the matching HttpOnly cookie is set alongside.</summary>
[ApiController]
[Route("api/antiforgery")]
[AllowAnonymous]
public sealed class AntiforgeryController(IAntiforgery antiforgery) : ControllerBase
{
    /// <summary>
    /// A token to send in the <c>X-XSRF-TOKEN</c> header of every POST, PUT, PATCH and DELETE. It belongs to
    /// the current user: fetch a new one after signing in or out.
    /// </summary>
    [HttpGet("token", Name = "GetAntiforgeryToken")]
    [ProducesResponseType<AntiforgeryTokenResponse>(StatusCodes.Status200OK)]
    public AntiforgeryTokenResponse Token()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        return new AntiforgeryTokenResponse(tokens.RequestToken!);
    }
}
