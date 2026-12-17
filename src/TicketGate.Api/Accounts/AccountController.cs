using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TicketGate.Api.Http;
using TicketGate.Application.Abstractions;
using TicketGate.Application.Accounts;

namespace TicketGate.Api.Accounts;

/// <summary>Sign-up, sign-in and sign-out. The session is an HttpOnly cookie (ADR 0003).</summary>
[ApiController]
[Route("api/account")]
[AllowAnonymous]
public sealed class AccountController(
    ICommandHandler<RegisterBuyerCommand, Result<Account>> registerBuyer,
    ICommandHandler<SignInCommand, Result<Account>> signIn,
    ICommandHandler<SignOutCommand, Result> signOut) : ControllerBase
{
    /// <summary>Creates a Buyer account and signs it in. No e-mail confirmation.</summary>
    /// <response code="409">There is already an account with this e-mail.</response>
    /// <response code="429">Too many attempts from this address; try again in a minute.</response>
    [HttpPost("register", Name = "Register")]
    [EnableRateLimiting(RateLimits.Account)]
    [ProducesResponseType<Account>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult<Account>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var registered = await registerBuyer.HandleAsync(
            new RegisterBuyerCommand(request.Name, request.Email, request.Password), cancellationToken);
        return registered.IsSuccess ? Created("/api/me", registered.Value) : this.ToProblem(registered.Failure!);
    }

    /// <summary>Signs in with e-mail and password. Five wrong passwords lock the account for five minutes.</summary>
    /// <response code="401">Wrong e-mail or password (the response does not say which).</response>
    /// <response code="423">The account is locked after repeated wrong passwords.</response>
    /// <response code="429">Too many attempts from this address; try again in a minute.</response>
    [HttpPost("login", Name = "Login")]
    [EnableRateLimiting(RateLimits.Account)]
    [ProducesResponseType<Account>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status423Locked, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<ActionResult<Account>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var signedIn = await signIn.HandleAsync(new SignInCommand(request.Email, request.Password), cancellationToken);
        return signedIn.IsSuccess ? signedIn.Value : this.ToProblem(signedIn.Failure!);
    }

    /// <summary>Ends the session (also fine without one).</summary>
    [HttpPost("logout", Name = "Logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await signOut.HandleAsync(new SignOutCommand(), cancellationToken);
        return NoContent();
    }
}
